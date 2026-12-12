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

    internal object Report(string connection, SignalingSnapshot peer, double intervalMs, long received, long sent, long forwarded, bool final)
    {
        var report = new
        {
            connection, session = peer.Session, account = peer.Account, intervalMs, final,
            receivedPackets = received - previous.Received, sentPackets = sent - previous.Sent, forwardedPayloads = forwarded - previous.Forwarded,
            retransmissions = Retransmissions, maxPendingDeliveries = MaxPendingDeliveries,
            droppedDeliveries = droppedDeliveries - reportedDrops,
            receive = Receive.Take(), processing = Processing.Take(), deliveryQueue = DeliveryQueue.Take(),
            send = Send.Take(), forwardTotal = ForwardTotal.Take(), roundTrip = RoundTrip.Take()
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
