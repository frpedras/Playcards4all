namespace Playcards4all.Players
{
    public sealed class PendingCardRequest
    {
        public string RequestId { get; }
        public string RequesterPlayerId { get; }
        public string TargetPlayerId { get; }

        public PendingCardRequest(string requestId, string requesterPlayerId, string targetPlayerId)
        {
            RequestId = requestId;
            RequesterPlayerId = requesterPlayerId;
            TargetPlayerId = targetPlayerId;
        }
    }
}
