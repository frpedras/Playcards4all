# Playcards4all
## Game Design Document (GDD)

**Version:** 0.2  
**Status:** Updated after initial design review  
**Target platform:** iOS (iPhone & iPad)  
**Orientation & UI:** Portrait, 2D UI (`uGUI`)  
**Engine:** Unity 6 (`6000.5.3f1`)

---

## 1. Product Overview

Playcards4all is a multiplayer virtual card table designed to let groups of friends play traditional card games together using their smartphones and tablets.

The primary use case is a group of friends physically sitting together, for example in a coffee shop, who want to play cards without having to place a physical deck on the table.

The application provides a shared virtual table, a configurable standard playing-card deck and multiplayer interactions.

It does not enforce the rules of individual card games. Players are free to play whatever game they want, using their own knowledge of the rules.

**Core principle: The app provides the cards and the table. The players provide the rules.**

## 2. Target Experience

- Open the application.
- Create or join a room using a short room code.
- Choose a display name.
- Join a shared virtual card table.
- Play freely with friends.
- No account registration or social network features required for the initial version.

The experience should be fast, straightforward and unobtrusive.

## 3. Players and Rooms

### 3.1 Player Limit

- Minimum to play together: 2 players.
- Maximum: 8 players per room.
- The room creator occupies one of the eight player positions.
- The host may enter and interact with the table alone while waiting for other players to join (also useful for setup and testing).

### 3.2 Room Creation

The room creator:
- Creates a room.
- Receives a short room code.
- Configures the deck.
- Becomes the room host.

Other players join by entering the room code.

### 3.3 Player Names

- Players enter a username when joining.
- Usernames are trimmed, 1–16 characters long, and unique within a room (case-insensitive).
- A username cannot be changed while inside an active room.
- No permanent account is required.

If a username already exists:
- **Host seat:** Takeover is **not allowed** (host migration is excluded from the initial version). The joining player must choose a different username.
- **Non-host seat:** The application offers:
  1. Continue using that username and replace the existing player.
  2. Choose a different username.

Taking over a non-host player requires explicit confirmation from the joining device. When confirmed:
- Control of that player's seat and private hand transfers to the new device.
- The previous device is disconnected with a `"Replaced"` notice.
- All players at the table see a brief notice that the seat was taken over (no silent takeovers).

### 3.4 Host Permissions

The host can:
- Remove players.
- Change the room ID without disconnecting existing players.
- End the room.

Changing the room ID invalidates the previous code for new connections.

All players, including the host, can freely manipulate public cards and use shared deck actions (including **Gather & Shuffle**).

## 4. Room and Player Connectivity

The preferred experience is offline local multiplayer between nearby iPhones and iPads, without requiring internet access or a Wi-Fi router (devices must have Wi-Fi turned on).

The host creates the room and other players connect using the room code.

Host migration is not part of the initial version.

### Host Interruption and Disconnection

- The host's screen stays awake while inside an active room to prevent accidental locking.
- If the host briefly switches apps or receives a phone call, the room pauses and shows a `"Waiting for host..."` notice to clients.
- If the host remains disconnected past a grace timeout (initially 2 minutes, tunable during testing) or explicitly ends the room, the room ends.

### Temporary Player Disconnections

When a player disconnects:
- Their seat remains occupied.
- Their hand remains in the room.
- Their cards remain private.
- Other players can continue playing.
- The **same device** can reconnect automatically using its stored session token (even if the host changed the room code).

If a **different device** tries to join with the same non-host username, the explicit takeover flow applies (§3.3).

Only one device can control a player seat at a time.

### Leaving and Removal

When a player leaves voluntarily or is removed by the host:
- Their hand cards are placed **face-down in the playing area where the player was sitting**.
- Card identities remain hidden until someone flips them face-up.
- No cards are lost from the deck.

## 5. Card Deck

Each room contains exactly one configurable standard playing-card deck.

### 5.1 Deck Configuration

Default configuration: **40 cards** (standard 52-card deck with **8s, 9s and 10s excluded**, **0 Jokers**).

When creating a room, the host can configure:
- Whether 8s are included (default: off).
- Whether 9s are included (default: off).
- Whether 10s are included (default: off).
- Number of Jokers: 0, 1 or 2 (default: 0).

The deck configuration is **locked permanently after room creation**. Changing it requires creating a new room.

The table displays a **small deck info badge** so players can see at a glance whether 8s, 9s, 10s and Jokers are active.

### 5.2 Deck Operations

- Players can draw only from the top of the deck.
- Players can deal the top card directly to another player's seat.
- Players can shuffle the deck.
- Players can return cards to the deck (top by default, or bottom).
- Any player can trigger **Gather & Shuffle** (with confirmation) to collect all cards back into the deck and shuffle for a new round.

All operations are available to everyone.

## 6. Table Layout

The application uses a **Portrait 2D UI (`uGUI`)** layout that scales cleanly across both iPhones and iPads.

The table contains:
- One shared deck (with the small deck info badge).
- One shared discard pile.
- One **generous central playing area** supporting free spatial positioning.
- Up to eight player positions.
- A private hand for each player.

The interface adapts to the number of players:
- Each player sees their own hand at the bottom of their screen, regardless of their actual seat around the table.
- Other players appear as compact seat badges along the top and sides.

### Seat-Relative Playing Area

Because each player sees themselves at the bottom, cards placed spatially in the playing area (for example, dragging a won trick of 4 cards near your own seat in Sueca) are mapped relative to player seat positions. A pile placed near Player A's seat appears near Player A's seat on every player's screen.

## 7. Card Interactions

### 7.1 Drawing and Dealing

- Drawing always retrieves the top card of the deck.
- Players can drag the top card into their own hand, or drag it directly onto another player's seat to **deal** it.
- The movement is visible to everyone, but the card identity remains private to the receiving player.

### 7.2 Private Hands

Each player controls their own hand.

Players can:
- View their own cards.
- Tap a card in their hand to safely raise/inspect it (does not play it).
- Drag cards within their hand to reorder them.
- Drag cards out of their hand to play, discard or return to the deck.

Other players:
- See the movement of cards.
- See the backs of cards.
- Never see card identities while they remain in a private hand.
- **Cannot** freely pull cards out of someone else's hand.

### 7.3 Requesting a Random Card From Another Player

- Tapping another player's hand/seat opens a menu option to **request a random card** from that player.
- The target player receives a **Yes / No** prompt.
- If they tap **Yes**, one random card transfers privately from their hand to the requester (other players only see the movement and updated hand counts).
- If they tap **No**, nothing moves.

To hand over a *specific* card, the player simply drops it **face-down in the playing area** for the other player to pick up.

### 7.4 Playing Cards & Face-Up / Face-Down Rules

Single-tap-to-play is intentionally **disabled** for the initial version to prevent accidental card exposure (to be revisited after phone testing).

Cards are moved by **dragging**:
- **Hand → Playing area:** Dragged **face-down** (hidden mid-drag so nothing is exposed prematurely) and lands **face-up** when dropped. Holding the card over the playing area before releasing shows an option to drop it **face-down**.
- **Deck → Playing area:** Dragged **face-down** and remains **face-down** when dropped. Holding the card over the playing area before releasing shows an option to drop it **face-up**.
- **Hand → Discard pile:** Dragged to discard and revealed face-up.
- **Hand → Deck:** Dragged to deck (returns to top by default, or bottom via hold option).
- **Face-down card in playing area:** **Tapping** it flips it **face-up** for everyone.

### 7.5 Public Playing Area

- Supports both face-up and face-down cards.
- Generous space allowing free manipulation and grouping (e.g., trick stacks near a player's seat).
- Players can pick up cards from the playing area and move them around or into their hand/discard/deck.
- Cards placed face-down remain hidden at the network layer until flipped face-up.

### 7.6 Discard Pile

- Cards placed in the discard pile are visible to everyone.
- Dragging or tapping the discard pile grabs the **top card** by default.
- **Holding** the discard pile opens a scrollable view so any card inside can be picked.
- While a player is browsing the discard pile, **a visible indicator is shown to everyone at the table** (mirroring real-life visibility when someone picks up the pile).
- The discard pile is not restricted by game rules.

### 7.7 Returning Cards to the Deck

- Dragging a card to the deck and releasing it returns it to the **top** by default.
- Holding a card over the deck displays a contextual choice designed for touch selection/release:
  - Return to top.
  - Return to bottom.

### 7.8 Shuffling and Gather & Shuffle

- Holding the deck displays a contextual option to **Shuffle** it.
- Anyone can shuffle the deck.
- **Gather & Shuffle** collects all cards from hands, the playing area and the discard pile back into the deck and shuffles them. It is available to **any player**, with a confirmation prompt to prevent accidental resets.
- Both actions are synchronised across all players without revealing deck order.

## 8. Information Visibility

The application distinguishes between private and public information at both the UI and network layers.

### Private Information
- Cards in a player's hand and their identities.
- Cards dragged from a player's hand before landing face-up.
- Face-down cards in the playing area (until flipped face-up).
- Cards dropped face-down when a player leaves or is removed.
- The ordered contents of the deck.

### Public Information
- Cards placed face-up in the playing area.
- Cards in the discard pile.
- Deck count and active deck configuration badge.
- Deck operations (draw, deal, return, shuffle, gather).
- Card movements and seat-relative positions.
- Whether a player is currently browsing the discard pile.
- Player positions, connection status and takeover notices.

## 9. Design Philosophy

Playcards4all should prioritise:

- Freedom of interaction.
- Simple and intuitive touch controls.
- Minimal setup.
- Fast room creation and joining.
- Real-time synchronisation.
- Privacy of individual hands and hidden cards.
- No unnecessary restrictions.

The application should feel like a real card table, not a conventional card game with automated rules.

## 10. Initial Version Scope

### Included
- iOS application (Portrait 2D UI, scaled for iPhone & iPad).
- Room creation and joining with short room codes.
- Up to eight players (host may wait/test alone).
- Single configurable deck (40-card default, locked after creation) + deck info badge.
- Private player hands with safe tap-to-inspect and drag-to-play.
- Dealing from deck to other players.
- Consent-based random card requests between players.
- Generous seat-relative public playing area supporting face-up and face-down cards.
- Discard pile (top card default + hold-to-browse with visible table indicator).
- Returning cards to top or bottom of deck.
- Shuffling and Gather & Shuffle (any player, with confirmation).
- Offline local multiplayer (no internet/router required, Wi-Fi ON).
- Disconnection, session-token reconnection and host pause/grace timeout.
- Non-host player takeover (self-confirm + table notice; host takeover blocked).
- Host room management (remove player, change room ID, end room).
- Hand cards dropped face-down at player's seat on leave/removal.

### Excluded for Initial Version
- Automatic rules for individual card games.
- Multiple decks.
- Host migration.
- Single-tap-to-play from hand (revisit after testing).
- Voice chat.
- Text chat.
- User accounts.
- Friend lists.
- Spectator mode.
- Cross-platform support.

## 11. Open Design Questions

- What exact grace timeout works best when the host briefly backgrounds the app (starting value: 2 minutes)?
- Should tapping a *face-up* card in the playing area also allow flipping it face-down, or keep that inside hold/menu only?
- Should cards be displayed with animations or snap quickly during drags, deals and shuffles?
- Should players be able to select and move multiple cards together (e.g., dragging a 4-card Sueca trick as a stack)?
- How should simultaneous grab attempts feel visually (instant drag preview + snap-back if rejected vs. soft lock)?
- Should single-tap-to-play (or double-tap-to-play) be revisited after testing drag-to-play on real phones?
- Should the host optionally save a local recovery snapshot to resume a room after an unexpected app crash?
