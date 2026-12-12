using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Org.BouncyCastle.Tls;

namespace ReVerse.Capture.Signaling;


public delegate void DatagramTap(string direction, IPEndPoint remote, ReadOnlySpan<byte> bytes);

internal sealed class DtlsDatagramTransport(
    Socket socket, IPEndPoint remoteEndPoint, int queueCapacity, int maxDatagramBytes,
    DatagramTap? datagramLog = null) : DatagramTransport
{
    internal IPEndPoint RemoteEndPoint => remoteEndPoint;
    private readonly object gate = new();
    private readonly Queue<(byte[] Bytes, long ArrivedAt)> incoming = new();
    private bool closed;
    private bool signaled;
    private long lastArrival;

    internal bool IsClosed { get { lock (gate) return closed; } }

    internal long LastArrival { get { lock (gate) return lastArrival; } }

    internal bool TryEnqueue(ReadOnlySpan<byte> datagram, long arrivedAt = 0)
    {
        lock (gate)
        {
            if (closed || incoming.Count >= queueCapacity || datagram.Length > maxDatagramBytes)
                return false;
            incoming.Enqueue((datagram.ToArray(), arrivedAt == 0 ? Stopwatch.GetTimestamp() : arrivedAt));
            Monitor.Pulse(gate);
            return true;
        }
    }

    internal void Signal()
    {
        lock (gate)
        {
            signaled = true;
            Monitor.Pulse(gate);
        }
    }

    internal bool WaitForActivity(int waitMillis)
    {
        long start = Stopwatch.GetTimestamp();
        lock (gate)
        {
            while (!closed && !signaled && incoming.Count == 0)
            {
                int remaining = waitMillis - (int)Math.Min(int.MaxValue, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                if (remaining <= 0) break;
                Monitor.Wait(gate, remaining);
            }
            signaled = false;
            return closed || incoming.Count != 0;
        }
    }

    public int GetReceiveLimit() => maxDatagramBytes;
    public int GetSendLimit() => maxDatagramBytes;

    public int Receive(byte[] buf, int off, int len, int waitMillis) =>
        Receive(buf.AsSpan(off, len), waitMillis);

    public int Receive(Span<byte> buffer, int waitMillis)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(waitMillis);
        long start = Stopwatch.GetTimestamp();
        lock (gate)
        {
            while (true)
            {
                if (closed)
                    throw new IOException("DTLS datagram transport is closed.");

                if (incoming.TryDequeue(out var datagram))
                {
                    lastArrival = datagram.ArrivedAt;
                    int length = Math.Min(buffer.Length, datagram.Bytes.Length);
                    datagram.Bytes.AsSpan(0, length).CopyTo(buffer);
                    return length;
                }


                if (waitMillis == 0)
                {
                    Monitor.Wait(gate);
                    continue;
                }

                int remaining = waitMillis - (int)Math.Min(int.MaxValue, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                if (remaining <= 0)
                    return -1;
                Monitor.Wait(gate, remaining);
            }
        }
    }

    public void Send(byte[] buf, int off, int len) => Send(buf.AsSpan(off, len));

    public void Send(ReadOnlySpan<byte> buffer)
    {
        if (buffer.Length > maxDatagramBytes)
            throw new IOException("DTLS datagram exceeds the configured limit.");
        lock (gate)
        {
            if (closed)
                throw new IOException("DTLS datagram transport is closed.");
        }

        try
        {
            int sent = socket.SendTo(buffer, SocketFlags.None, remoteEndPoint);
            if (sent != buffer.Length)
                throw new IOException("DTLS datagram could not be sent completely.");
            datagramLog?.Invoke("backendToClient", remoteEndPoint, buffer);
        }
        catch (SocketException)
        {
            throw new IOException("DTLS UDP send failed.");
        }
        catch (ObjectDisposedException)
        {
            throw new IOException("DTLS UDP socket is closed.");
        }
    }

    public void Close()
    {
        lock (gate)
        {
            closed = true;
            incoming.Clear();
            Monitor.PulseAll(gate);
        }
    }
}
