using System;
using Playcards4all.Cards;
using UnityEngine;

namespace Playcards4all.Networking
{
    public static class MessageTypes
    {
        public const string ActionRequest = "action";
        public const string StateSnapshot = "snapshot";
        public const string JoinResult = "join_result";
        public const string Replaced = "replaced";
        public const string RoomEnded = "room_ended";
        public const string ActionError = "error";
    }

    public enum RoomActionType
    {
        None = 0,
        Join = 1,
        Reconnect = 2,
        Takeover = 3,
        Draw = 4,
        Deal = 5,
        HandToPlayArea = 6,
        DeckToPlayArea = 7,
        FlipPlayAreaCard = 8,
        MovePlayAreaCard = 9,
        PlayAreaToHand = 10,
        HandToDiscard = 11,
        PlayAreaToDiscard = 12,
        ReturnHandToDeck = 13,
        ReturnPlayAreaToDeck = 14,
        ReorderHand = 15,
        TakeTopDiscardToHand = 16,
        TakeDiscardCardToHand = 17,
        TakeTopDiscardToPlayArea = 18,
        SetDiscardBrowsing = 19,
        ShuffleDeck = 20,
        GatherAndShuffle = 21,
        RequestRandomCard = 22,
        RespondRandomCardRequest = 23,
        LeaveRoom = 24,
        KickPlayer = 25,
        ChangeRoomId = 26,
        EndRoom = 27,
        ClearPlayAreaToDiscard = 28,
        ShuffleDiscardPile = 29
    }

    [Serializable]
    public sealed class NetworkEnvelope
    {
        public string type;
        public ulong stateVersion;
        public string payloadJson;

        public static string Pack<T>(string type, ulong stateVersion, T payload)
        {
            var envelope = new NetworkEnvelope
            {
                type = type,
                stateVersion = stateVersion,
                payloadJson = JsonUtility.ToJson(payload)
            };

            return JsonUtility.ToJson(envelope);
        }

        public static NetworkEnvelope Unpack(string rawJson)
        {
            return JsonUtility.FromJson<NetworkEnvelope>(rawJson);
        }
    }

    [Serializable]
    public sealed class ActionRequestMessage
    {
        public RoomActionType action;
        public string username;
        public string sessionToken;
        public string roomId;
        public string publicInstanceId;
        public string targetPlayerId;
        public string requestId;
        public int targetSeatIndex;
        public int targetIndex;
        public bool boolValue;
        public Vector2 canonicalPosition;
    }

    [Serializable]
    public sealed class JoinResultMessage
    {
        public bool success;
        public bool requiresTakeoverConfirmation;
        public bool isHostSeatBlocked;
        public string playerId;
        public string sessionToken;
        public string error;
    }

    [Serializable]
    public sealed class NoticeMessage
    {
        public string reason;
    }

    [Serializable]
    public sealed class PublicCardDto
    {
        public string publicInstanceId;
        public bool isFaceUp;
        public bool hasIdentity;
        public int suit = -1;
        public int rank = -1;
        public Vector2 canonicalPosition;
        public int zIndex;
    }

    [Serializable]
    public sealed class PrivateCardDto
    {
        public string publicInstanceId;
        public int suit;
        public int rank;
    }

    [Serializable]
    public sealed class PlayerSummaryDto
    {
        public string playerId;
        public string username;
        public int seatIndex;
        public bool isHost;
        public bool isConnected;
        public bool isBrowsingDiscard;
        public int handCount;
        public int handMoveCount;
    }

    [Serializable]
    public sealed class PendingRequestDto
    {
        public string requestId;
        public string requesterPlayerId;
        public string requesterUsername;
    }

    // Privacy-filtered state snapshot sent individually to each client.
    // Deck order is NEVER included; hidden play-area cards omit suit/rank.
    [Serializable]
    public sealed class PlayerViewSnapshot
    {
        public string roomId;
        public ulong stateVersion;
        public ulong shuffleSequence;
        public int deckCount;
        public DeckConfig deckConfig;
        public bool hostPaused;
        public string noticeText;
        public string lastActorPlayerId;

        public string myPlayerId;
        public int mySeatIndex;
        public string mySessionToken;
        public PrivateCardDto[] myHand;

        public PlayerSummaryDto[] players;
        public PublicCardDto[] playArea;
        public PublicCardDto[] discardPile;
        public PendingRequestDto[] incomingRequests;
    }
}
