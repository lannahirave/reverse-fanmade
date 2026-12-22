using System.Text.Json.Nodes;
using ReVerse.Traffic;

namespace ReVerse.Capture.Signaling;

internal sealed class SignalingTiming
{
    internal LatencyWindow Receive { get; } = new();
    internal LatencyWindow Processing { get; } = new();
    internal LatencyWindow DeliveryQueue { get; } = new();
    internal LatencyWindow Send { get; } = new();
    internal LatencyWindow ForwardTotal { get; } = new();
    internal LatencyWindow RoundTrip { get; } = new();
    internal int Retransmissions { get; set; }
    private int MaxPendingDeliveries { get; set; }
    private long droppedDeliveries;
    private long reportedDrops;
    private (long Received, long Sent, long Forwarded) previous;

    internal void Observe((int Peak, long Dropped) deliveries)
    {
        MaxPendingDeliveries = Math.Max(MaxPendingDeliveries, deliveries.Peak);
        droppedDeliveries = Math.Max(droppedDeliveries, deliveries.Dropped);
    }

    internal JsonObject Report(string connection, SignalingSnapshot peer, double intervalMs, long received, long sent, long forwarded, bool final)
    {
        var report = new JsonObject
        {
            ["connection"] = connection, ["session"] = peer.Session, ["account"] = peer.Account, ["intervalMs"] = intervalMs, ["final"] = final,
            ["receivedPackets"] = received - previous.Received, ["sentPackets"] = sent - previous.Sent, ["forwardedPayloads"] = forwarded - previous.Forwarded,
            ["retransmissions"] = Retransmissions, ["maxPendingDeliveries"] = MaxPendingDeliveries,
            ["droppedDeliveries"] = droppedDeliveries - reportedDrops,
            ["receive"] = Receive.Take().ToJson(), ["processing"] = Processing.Take().ToJson(), ["deliveryQueue"] = DeliveryQueue.Take().ToJson(),
            ["send"] = Send.Take().ToJson(), ["forwardTotal"] = ForwardTotal.Take().ToJson(), ["roundTrip"] = RoundTrip.Take().ToJson()
        };
        Reset(received, sent, forwarded);
        return report;
    }

    internal void Reset(long received, long sent, long forwarded)
    {
        previous = (received, sent, forwarded);
        reportedDrops = droppedDeliveries;
        Retransmissions = MaxPendingDeliveries = 0;
    }
}
