using System.Collections.Generic;
using System.Linq;
using Playcards4all.Players;
using Playcards4all.Table;

namespace Playcards4all.Networking
{
    public static class SnapshotBuilder
    {
        public static PlayerViewSnapshot BuildForPlayer(
            RoomTableState table,
            PlayerState recipient,
            bool hostPaused = false,
            string noticeText = null,
            string lastActorPlayerId = null)
        {
            var snapshot = new PlayerViewSnapshot
            {
                roomId = table.RoomId,
                stateVersion = table.StateVersion,
                shuffleSequence = table.ShuffleSequence,
                deckCount = table.DeckCount,
                deckConfig = table.DeckConfig,
                hostPaused = hostPaused,
                noticeText = noticeText ?? string.Empty,
                lastActorPlayerId = lastActorPlayerId ?? string.Empty,

                myPlayerId = recipient.PlayerId,
                mySeatIndex = recipient.SeatIndex,
                mySessionToken = recipient.SessionToken,
                myHand = BuildPrivateHand(recipient),

                players = BuildPlayerSummaries(table),
                playArea = BuildPlayArea(table),
                discardPile = BuildDiscardPile(table),
                incomingRequests = BuildIncomingRequests(table, recipient.PlayerId)
            };

            return snapshot;
        }

        private static PrivateCardDto[] BuildPrivateHand(PlayerState recipient)
        {
            IReadOnlyList<TableCard> hand = recipient.Hand;
            var result = new PrivateCardDto[hand.Count];

            for (int i = 0; i < hand.Count; i++)
            {
                TableCard card = hand[i];
                result[i] = new PrivateCardDto
                {
                    publicInstanceId = card.PublicInstanceId,
                    suit = (int)card.Card.Suit,
                    rank = (int)card.Card.Rank
                };
            }

            return result;
        }

        private static PlayerSummaryDto[] BuildPlayerSummaries(RoomTableState table)
        {
            IReadOnlyList<PlayerState> players = table.Players;
            var result = new PlayerSummaryDto[players.Count];

            for (int i = 0; i < players.Count; i++)
            {
                PlayerState player = players[i];
                result[i] = new PlayerSummaryDto
                {
                    playerId = player.PlayerId,
                    username = player.Username,
                    seatIndex = player.SeatIndex,
                    isHost = player.IsHost,
                    isConnected = player.IsConnected,
                    isBrowsingDiscard = Enumerable.Contains(table.ActiveDiscardViewers, player.PlayerId),
                    handCount = player.Hand.Count,
                    handMoveCount = player.HandMoveCount
                };
            }

            return result;
        }

        private static PublicCardDto[] BuildPlayArea(RoomTableState table)
        {
            IReadOnlyList<TableCard> playArea = table.PlayArea;
            var result = new PublicCardDto[playArea.Count];

            for (int i = 0; i < playArea.Count; i++)
            {
                TableCard card = playArea[i];
                bool reveal = card.IsFaceUp;

                result[i] = new PublicCardDto
                {
                    publicInstanceId = card.PublicInstanceId,
                    isFaceUp = reveal,
                    hasIdentity = reveal,
                    suit = reveal ? (int)card.Card.Suit : -1,
                    rank = reveal ? (int)card.Card.Rank : -1,
                    canonicalPosition = card.NormalizedPosition,
                    zIndex = card.ZIndex
                };
            }

            return result;
        }

        private static PublicCardDto[] BuildDiscardPile(RoomTableState table)
        {
            IReadOnlyList<TableCard> discard = table.DiscardPile;
            var result = new PublicCardDto[discard.Count];

            for (int i = 0; i < discard.Count; i++)
            {
                TableCard card = discard[i];
                result[i] = new PublicCardDto
                {
                    publicInstanceId = card.PublicInstanceId,
                    isFaceUp = true,
                    hasIdentity = true,
                    suit = (int)card.Card.Suit,
                    rank = (int)card.Card.Rank,
                    canonicalPosition = card.NormalizedPosition,
                    zIndex = card.ZIndex
                };
            }

            return result;
        }

        private static PendingRequestDto[] BuildIncomingRequests(RoomTableState table, string recipientPlayerId)
        {
            var list = new List<PendingRequestDto>();
            IReadOnlyList<PendingCardRequest> pending = table.PendingCardRequests;

            for (int i = 0; i < pending.Count; i++)
            {
                PendingCardRequest req = pending[i];
                if (req.TargetPlayerId != recipientPlayerId)
                {
                    continue;
                }

                PlayerState requester = table.FindPlayerById(req.RequesterPlayerId);
                list.Add(new PendingRequestDto
                {
                    requestId = req.RequestId,
                    requesterPlayerId = req.RequesterPlayerId,
                    requesterUsername = requester != null ? requester.Username : "Player"
                });
            }

            return list.ToArray();
        }
    }
}
