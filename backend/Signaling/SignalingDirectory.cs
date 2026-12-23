using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using ReVerse.Capture.Matchmaking;

namespace ReVerse.Capture.Signaling;

public sealed record SignalingMember(string Account, uint Nonce);
public sealed record SignalingSnapshot(string Session, string Account, ushort Number, uint Nonce,
    ushort Representative, IReadOnlyList<SignalingPeerInfo> Peers);
public sealed record SignalingPeerInfo(string Account, ushort Number, uint Nonce);
public sealed record SignalingDelivery(byte Family, byte Operation, byte Qualifier, byte[] Body, byte Descriptor = 0x1c, string? ForwardingId = null, string? SenderAccount = null)
{
    public long QueuedAt { get; init; } = Stopwatch.GetTimestamp();
    public long ArrivedAt { get; init; }
    public bool IsReliable => (Descriptor & 8) != 0;
}


public enum DeliveryResult { Queued, Dropped, RecipientLeft, Unavailable }

public sealed class SignalingDirectory(SignalingOptions options)
{
    private const int UsualNumbers = 10;
    private readonly DirectoryLock gate = new();
    private readonly Dictionary<string, Allocation> sessions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Peer> identities = new(StringComparer.Ordinal);
    private bool listening;

    public Action<string, string, string>? MemberLost { get; set; }

    private sealed class Allocation(string session, string representative, DateTimeOffset deadline)
    {
        public string Session { get; } = session;
        public string Representative { get; set; } = representative;
        public DateTimeOffset Deadline { get; } = deadline;
        public DateTimeOffset HardDeadline { get; set; }
        public bool Active { get; set; }
        public bool Failed { get; set; }
        public bool TopologyPending { get; set; }
        public List<(ushort Number, uint Nonce)> Retired { get; } = [];

        public void Retire(Peer peer)
        {
            Retired.RemoveAll(entry => entry.Number == peer.Number);
            Retired.Add((peer.Number, peer.Member.Nonce));
        }

        private readonly List<Peer> peers = [];
        private readonly Dictionary<string, Peer> byAccount = new(StringComparer.Ordinal);
        private readonly HashSet<string> connections = new(StringComparer.Ordinal);
        private SignalingPeerInfo[]? roster;
        private bool allConnected;

        public IReadOnlyList<Peer> Peers => peers;
        public Peer? Find(string account) => byAccount.GetValueOrDefault(account);
        public bool HasConnection(string connection) => connections.Contains(connection);
        public bool AllConnected => allConnected || (allConnected = peers.All(p => p.Connection is not null));
        public IReadOnlyList<SignalingPeerInfo> Roster =>
            roster ??= peers.Select(p => new SignalingPeerInfo(p.Member.Account, p.Number, p.Member.Nonce)).ToArray();

        public void Add(Peer peer)
        {
            peers.Add(peer);
            byAccount.Add(peer.Member.Account, peer);
            roster = null;
            allConnected = false;
        }

        public void Remove(Peer peer)
        {
            peers.Remove(peer);
            byAccount.Remove(peer.Member.Account);
            if (peer.Connection is { } connection) connections.Remove(connection);
            roster = null;
        }

        public void Connect(Peer peer, string connection)
        {
            peer.Connection = connection;
            connections.Add(connection);
        }
    }

    private sealed class Peer(Allocation allocation, SignalingMember member, ushort number)
    {
        public Allocation Allocation { get; } = allocation;
        public SignalingMember Member { get; } = member;
        public ushort Number { get; } = number;
        public string Identity { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        public byte[] Psk { get; } = RandomNumberGenerator.GetBytes(32);
        public byte[] Secret { get; } = Encoding.ASCII.GetBytes(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
        public string? Connection { get; set; }
        public Action? DeliveryReady { get; set; }
        public long DroppedDeliveries;
        public int PeakDeliveries { get; set; }
        public bool Registered { get; set; }
        private long lastSeen = DateTimeOffset.UtcNow.UtcTicks;
        public DateTimeOffset LastSeen
        {
            get => new(Interlocked.Read(ref lastSeen), TimeSpan.Zero);
            set => Interlocked.Exchange(ref lastSeen, value.UtcTicks);
        }
        public Channel<SignalingDelivery> Out { get; } = Channel.CreateBounded<SignalingDelivery>(128);
    }

    private sealed class DirectoryLock
    {
        private readonly ReaderWriterLockSlim inner = new();

        public ReadScope Read() { inner.EnterReadLock(); return new(inner); }
        public WriteScope Write() { inner.EnterWriteLock(); return new(inner); }

        public readonly struct ReadScope(ReaderWriterLockSlim inner) : IDisposable { public void Dispose() => inner.ExitReadLock(); }
        public readonly struct WriteScope(ReaderWriterLockSlim inner) : IDisposable { public void Dispose() => inner.ExitWriteLock(); }
    }

    public bool IsListening { get { using (gate.Read()) return listening; } }
    public void SetListening(bool value) { using (gate.Write()) listening = value; }

    public bool Allocate(string session, string representative, IReadOnlyList<SignalingMember> members, DateTimeOffset deadline)
    {
        using (gate.Write())
        {
            if (!listening) return false;
            if (sessions.ContainsKey(session)) return true;
            ValidateMembers(representative, members);
            if (identities.Count + members.Count > options.MaxConnections) return false;
            sessions.Add(session, Create(session, representative, members, deadline));
            return true;
        }
    }

    public bool Replace(string session, string representative, IReadOnlyList<SignalingMember> members, DateTimeOffset deadline)
    {
        using (gate.Write())
        {
            if (!listening) return false;
            ValidateMembers(representative, members, allowSingle: true);
            if (!sessions.TryGetValue(session, out var allocation) || !Valid(allocation)) return false;
            if (allocation.Representative != representative) throw new InvalidDataException("Invalid signaling representative.");
            var requested = members.ToDictionary(member => member.Account, StringComparer.Ordinal);
            foreach (var peer in allocation.Peers)
                if (requested.TryGetValue(peer.Member.Account, out var member) && member.Nonce != peer.Member.Nonce)
                    throw new InvalidDataException("Signaling member nonce changed.");
            var removed = allocation.Peers.Where(peer => !requested.ContainsKey(peer.Member.Account)).ToArray();
            var added = members.Where(member => allocation.Find(member.Account) is null).ToArray();
            if (identities.Count - removed.Length + added.Length > options.MaxConnections) return false;
            foreach (var peer in removed)
            {
                allocation.Retire(peer);
                allocation.Remove(peer);
                RemovePeer(peer);
            }
            var used = allocation.Peers.Select(peer => peer.Number).ToHashSet();
            var numbers = Math.Max(members.Count, UsualNumbers);
            foreach (var member in added)
            {
                var number = Enumerable.Range(1, numbers).Select(value => (ushort)value).Where(value => !used.Contains(value))
                    .MinBy(value => allocation.Retired.FindIndex(entry => entry.Number == value));
                used.Add(number);
                var peer = new Peer(allocation, member, number);
                allocation.Add(peer);
                identities.Add(peer.Identity, peer);
            }
            allocation.TopologyPending = added.Length != 0;
            return true;
        }
    }

    public bool Leave(string session, string account, string representative)
    {
        var wake = new List<Action?>();
        using (gate.Write())
        {
            if (!sessions.TryGetValue(session, out var allocation) || !Valid(allocation) || !allocation.Active) return false;
            var peer = allocation.Find(account);
            if (peer is null || account == representative || allocation.Find(representative) is null) return false;
            allocation.Representative = representative;
            allocation.Retire(peer);
            allocation.Remove(peer);
            RemovePeer(peer);
            allocation.TopologyPending &= allocation.Peers.Any(p => !p.Registered);
            var body = new WireWriter();
            body.WriteBytes16(Encoding.ASCII.GetBytes(session));
            body.WriteUInt16(peer.Number);
            var notice = new SignalingDelivery(3, 2, 0x10, body.ToArray());
            foreach (var remaining in allocation.Peers.Where(p => p.Registered))
            {
                if (!remaining.Out.Writer.TryWrite(notice)) continue;
                remaining.PeakDeliveries = Math.Max(remaining.PeakDeliveries, remaining.Out.Reader.Count);
                wake.Add(remaining.DeliveryReady);
            }
        }
        foreach (var ready in wake) ready?.Invoke();
        return true;
    }

    public JsonObject? Descriptor(string session, string account)
    {
        using (gate.Read())
        {
            if (!listening) return null;
            if (!sessions.TryGetValue(session, out var allocation) || !Valid(allocation)) return null;
            var peer = allocation.Find(account);
            return peer is null ? null : new JsonObject
            {
                ["endpoints"] = new JsonArray(new JsonObject
                {
                    ["protocol"] = "DTLS", ["identityHint"] = peer.Identity, ["psk"] = Convert.ToHexString(peer.Psk),
                    ["server"] = new JsonObject { ["host"] = options.PublicHost, ["port"] = options.PublicPort }
                }),
                ["secret"] = Encoding.ASCII.GetString(peer.Secret)
            };
        }
    }

    public byte[]? LookupPsk(byte[] identity)
    {
        using (gate.Read())
            return TryPeer(identity, out var peer) && Valid(peer.Allocation) ? peer.Psk.ToArray() : null;
    }

    public SignalingSnapshot? Attach(byte[] identity, string connection, Action? deliveryReady = null)
    {
        using (gate.Write())
        {
            if (!TryPeer(identity, out var peer) || !Valid(peer.Allocation) || peer.Connection is not null) return null;
            peer.Allocation.Connect(peer, connection);
            peer.DeliveryReady = deliveryReady;
            peer.LastSeen = DateTimeOffset.UtcNow;
            return Snapshot(peer);
        }
    }

    public bool Register(string session, string account, string connection, byte[] secret, SignalingDelivery reply)
    {
        Action? wake;
        using (gate.Write())
        {
            var peer = Find(session, account, connection);
            if (peer is null || !CryptographicOperations.FixedTimeEquals(peer.Secret, secret)) return false;
            if (!peer.Out.Writer.TryWrite(reply)) { peer.Allocation.Failed = true; return false; }
            peer.PeakDeliveries = Math.Max(peer.PeakDeliveries, peer.Out.Reader.Count);
            wake = peer.DeliveryReady;
            peer.Registered = true;
            peer.LastSeen = DateTimeOffset.UtcNow;
        }
        wake?.Invoke();
        return true;
    }

    public bool AllRegistered(string session, string? connection = null)
    {
        using (gate.Read())
        {
            var allocation = Select(session, connection);
            return allocation is not null && allocation.Peers.All(p => p.Registered);
        }
    }

    public bool Activate(string session, string? connection = null)
    {
        using (gate.Write())
        {
            var allocation = Select(session, connection);
            if (allocation is null || !allocation.Peers.All(p => p.Registered)) return false;
            if (!allocation.Active)
            {
                allocation.Active = true;
                allocation.TopologyPending = false;
                return true;
            }
            if (!allocation.TopologyPending) return false;
            allocation.TopologyPending = false;
            return true;
        }
    }

    public bool Touch(string session, string account, string connection)
    {
        using (gate.Read())
        {
            var peer = Find(session, account, connection);
            if (peer is null) return false;
            peer.LastSeen = DateTimeOffset.UtcNow;
            return true;
        }
    }

    public bool IsAlive(string session)
    {
        using (gate.Read()) return sessions.TryGetValue(session, out var allocation) && Valid(allocation);
    }

    public bool IsActive(string session)
    {
        using (gate.Read()) return sessions.TryGetValue(session, out var allocation) && Valid(allocation) && allocation.Active;
    }

    public bool IsAttached(string session, string account, string connection)
    { using (gate.Read()) return Find(session, account, connection) is not null; }

    public bool Queue(string session, string account, SignalingDelivery delivery, string? connection = null) =>
        Deliver(session, account, delivery, connection) == DeliveryResult.Queued;

    public DeliveryResult Deliver(string session, string account, SignalingDelivery delivery, string? connection = null)
    {
        Action? wake;
        using (gate.Read())
        {
            var allocation = Select(session, connection);
            if (allocation is null) return DeliveryResult.Unavailable;
            var peer = allocation.Find(account);
            if (peer is null) return DeliveryResult.RecipientLeft;
            if (!peer.Registered) return DeliveryResult.Unavailable;
            if (!peer.Out.Writer.TryWrite(delivery))
            {
                if (delivery.IsReliable)
                {
                    allocation.Failed = true;
                    return DeliveryResult.Unavailable;
                }
                Interlocked.Increment(ref peer.DroppedDeliveries);
                return DeliveryResult.Dropped;
            }
            peer.PeakDeliveries = Math.Max(peer.PeakDeliveries, peer.Out.Reader.Count);
            wake = peer.DeliveryReady;
        }
        wake?.Invoke();
        return DeliveryResult.Queued;
    }

    public SignalingDelivery? Dequeue(string session, string account, string connection)
    {
        using (gate.Read())
            return Find(session, account, connection) is { } peer && peer.Out.Reader.TryRead(out var message) ? message : null;
    }

    public (int Peak, long Dropped) DeliveryStatus(string session, string account, string connection)
    {
        using (gate.Read())
        {
            if (Find(session, account, connection) is not { } peer) return default;
            var status = (peer.PeakDeliveries, peer.DroppedDeliveries);
            peer.PeakDeliveries = peer.Out.Reader.Count;
            return status;
        }
    }

    public void Detach(string session, string account, string connection)
    {
        using (gate.Write())
        {
            var peer = Find(session, account, connection);
            if (peer is not null) peer.Allocation.Failed = true;
        }
    }

    public void Disconnect(string session, string account, string connection, string reason)
    {
        try { if (IsAttached(session, account, connection)) MemberLost?.Invoke(session, account, reason); }
        finally { Detach(session, account, connection); }
    }

    public void Remove(string session)
    {
        using (gate.Write())
        {
            if (sessions.Remove(session, out var allocation)) RemovePeers(allocation);
        }
    }

    private Allocation Create(string session, string representative, IReadOnlyList<SignalingMember> members, DateTimeOffset deadline)
    {
        var allocation = new Allocation(session, representative, deadline)
        { HardDeadline = DateTimeOffset.UtcNow.AddSeconds(options.MaxSessionSeconds) };
        ushort number = 1;
        foreach (var member in members.OrderBy(m => m.Account, StringComparer.Ordinal))
        {
            var peer = new Peer(allocation, member, number++);
            allocation.Add(peer);
            identities.Add(peer.Identity, peer);
        }
        return allocation;
    }

    private void RemovePeers(Allocation allocation)
    {
        foreach (var peer in allocation.Peers) RemovePeer(peer);
    }

    private void RemovePeer(Peer peer)
    {
        identities.Remove(peer.Identity);
        CryptographicOperations.ZeroMemory(peer.Psk);
        CryptographicOperations.ZeroMemory(peer.Secret);
        peer.Out.Writer.TryComplete();
    }

    private static void ValidateMembers(string representative, IReadOnlyList<SignalingMember> members, bool allowSingle = false)
    {
        var minimum = allowSingle ? 1 : MatchSize.Minimum;
        if (members.Count < minimum || members.Count > MatchSize.Maximum
            || members.Select(m => m.Account).Distinct().Count() != members.Count
            || !members.Any(m => m.Account == representative)) throw new InvalidDataException("Invalid signaling membership.");
    }

    private bool Valid(Allocation allocation)
    {
        var now = DateTimeOffset.UtcNow;
        return listening && !allocation.Failed && now < allocation.HardDeadline
            && (allocation.Active ? allocation.AllConnected || allocation.Peers.All(p => p.Connection is not null || now - p.LastSeen < TimeSpan.FromSeconds(options.IdleTimeoutSeconds)) : now < allocation.Deadline);
    }

    private Allocation? Select(string session, string? connection)
    {
        if (!sessions.TryGetValue(session, out var allocation) || !Valid(allocation)) return null;
        if (connection is null || allocation.HasConnection(connection)) return allocation;
        return null;
    }

    private Peer? Find(string session, string account, string connection)
    {
        return Select(session, connection)?.Find(account) is { } peer && peer.Connection == connection ? peer : null;
    }

    public SignalingSnapshot? Current(string session, string account, string connection)
    {
        using (gate.Read())
            return Find(session, account, connection) is { } peer ? Snapshot(peer) : null;
    }

    public bool IsRetired(string session, string connection, ushort number)
    {
        using (gate.Read())
        {
            var allocation = Select(session, connection);
            return allocation is not null && allocation.Retired.Any(entry => entry.Number == number);
        }
    }

    public bool IsRetired(string session, string connection, ushort number, uint nonce)
    {
        using (gate.Read())
        {
            var allocation = Select(session, connection);
            return allocation is not null && allocation.Retired.Contains((number, nonce));
        }
    }

    private bool TryPeer(byte[] identity, out Peer peer)
    {
        peer = null!;
        return identity.Length is > 0 and <= 39 && identity.All(b => b is >= 0x21 and <= 0x7e)
            && identities.TryGetValue(Encoding.ASCII.GetString(identity), out peer!);
    }

    private static SignalingSnapshot Snapshot(Peer peer) => new(peer.Allocation.Session, peer.Member.Account,
        peer.Number, peer.Member.Nonce, peer.Allocation.Find(peer.Allocation.Representative)!.Number, peer.Allocation.Roster);
}
