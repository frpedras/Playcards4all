# Playcards4all
## Technical Design Document (TDD)

**Version:** 0.2  
**Status:** Updated architecture baseline  
**Engine:** Unity `6000.5.3f1`  
**Target platform:** iOS (iPhone & iPad, minimum iOS `15.0`)  
**Orientation & UI:** Portrait, 2D UI (`uGUI`)  
**Rendering:** URP  
**Primary language:** C#

---

## 1. Technical Objectives

The technical architecture must support:

1. Real-time multiplayer card manipulation.
2. Offline local communication between nearby iPhones and iPads without internet or a router.
3. Strict network-level privacy for hands, hidden deck order and face-down cards.
4. Consistent shared table state with seat-relative spatial positioning.
5. Up to eight players.
6. Seamless same-device reconnection and explicit non-host player takeover.
7. Graceful handling of iOS background suspension and host interruptions.
8. A simple, readable architecture avoiding unnecessary frameworks or abstractions.

Development target hardware available for testing: **Mac with Xcode, 2 iPhones and 2 iPads**.

## 2. Proposed Architecture

### 2.1 Host-Authoritative Model

The architecture uses a host-authoritative model, aligned with Apple's **TN3213** guidance (designating one device as server/listener and others as clients rather than building a symmetric mesh).

One player creates the room and becomes its host. The host maintains the authoritative game state:
- Deck order and configuration.
- Public and face-down playing-area cards and seat-relative positions.
- Discard pile and active discard-pile viewer(s).
- Player seats, connection status and session tokens.
- Private player hands.
- Pending random-card transfer requests.

Clients send action requests to the host. The host validates and processes requests sequentially on Unity's main thread, increments `stateVersion`, and sends each client its authorised view of the state.

### 2.2 Network Topology

- One host device.
- Up to seven connected client devices.
- Direct local peer-to-peer communication (no external server required).
- Host migration is excluded from the initial version.

### 2.3 Thin Transport Seam

Keep a single minimal C# transport boundary between game/room logic and the platform networking implementation so that:
- iOS builds use the native **`Network.framework`** Swift plugin.
- Unity Editor testing can use a simple **local loopback / localhost** transport without deploying to physical devices for every gameplay iteration.

Do not build heavy networking abstractions or install third-party networking frameworks without approval.

## 3. Networking Strategy

### 3.1 Selected Primary Approach: Apple `Network.framework`

Use Apple's **`Network.framework`** (`NWListener`, `NWBrowser`, `NWConnection`) with:
- `parameters.includePeerToPeer = true` — enables direct offline peer-to-peer Wi-Fi (AWDL / `awdl0`) without a router or internet, and bypasses coffee-shop Wi-Fi AP/client isolation.
- **Bonjour discovery** using a short service type (e.g., `_playcards._tcp`, within the 15-character DNS-SD limit) and TXT records for room-code matching.
- **TLS with Pre-Shared Key (PSK)** (derived from the room code) so traffic is encrypted over the air and room codes are verified at connection time. Unlike MultipeerConnectivity, `Network.framework` does **not** encrypt automatically.

Key platform requirements and constraints:
- Devices **must have Wi-Fi turned ON** (no internet required). `Network.framework` does **not** fall back to Bluetooth alone.
- `Info.plist` must declare **`NSLocalNetworkUsageDescription`** and **`NSBonjourServices`**.
- Users can deny the Local Network prompt; the app must detect denied/waiting states and direct the user to iOS Settings (or ask them to turn on Wi-Fi if disabled).
- Compatible with **iOS 15+** (matching current `ProjectSettings.asset` `iOSTargetOSVersionString: 15.0`).

### 3.2 Deferred / Rejected Alternatives

- **Apple Wi-Fi Aware (NAN):** Deferred for v1. Requires **iOS 26+**, **iPhone 12+**, the `com.apple.developer.wifi-aware` entitlement, `WiFiAwareServices` in `Info.plist`, and mandatory system-managed **PIN pairing UI (`DeviceDiscoveryUI`)** before opening sockets. This excludes older hardware/OS versions and adds heavy friction compared to entering a short room code.
- **MultipeerConnectivity:** Rejected. Formally deprecated by Apple (see **TN3213**: *Moving from Multipeer Connectivity to Network framework*) and capped at a hard maximum of 8 peers.

### 3.3 Unity `6000.5` Integration & Build Environment

- Unity `6000.5` introduced the **Swift Xcode project type and Unity Swift API** for iOS/tvOS, making native Swift integration for `Network.framework` simpler than legacy Objective-C++ bridging headers. Validate exact callback interoperability in the early networking spike.
- **Build environment note:** Because the primary workspace is currently on Windows, compiling the Xcode project, configuring signing/entitlements (`Info.plist`), running native Swift plugins and testing on physical devices require **macOS + Xcode**.
- Remember to replace the template iOS bundle identifier (`com.Unity-Technologies.com.unity.template.urp-blank`) before device signing (with user approval).

### 3.4 Early Validation Checklist

Before building full room UI, prove in a minimal spike:
- 2 real devices (e.g., 2 iPhones) discover each other via Bonjour with **no internet and no router**.
- Client joins using room code with **TLS/PSK** enabled.
- Reliable message framing works in both directions with background callbacks marshalled safely to Unity's main thread.
- Repeat with **all 4 available devices** (2 iPhones + 2 iPads), including Wi-Fi-connected vs. disconnected states and brief app backgrounding.
- Plan an **8-device stress test** before releasing v1, as AWDL shares one Wi-Fi radio across virtual interfaces (`en0` / `awdl0`) and congested coffee-shop environments can cause channel-hopping latency or drops.

## 4. Game State Model

The host maintains the authoritative room state using simple C# classes:

### Room
- `RoomId` (short code, rotatable without disconnecting active players).
- `HostPlayerId`.
- `DeckConfig` (locked after creation: `Include8`, `Include9`, `Include10`, `JokerCount`; default **40 cards**, `0` Jokers).
- `StateVersion` (`ulong`, incremented on every accepted mutation).
- `ShuffleSequence` (`ulong`, incremented on every shuffle/gather so clients can trigger feedback without seeing deck order).
- `HostConnectionStatus` (active / briefly paused).
- `Players` (ordered seat collection, max 8).
- `Deck` (ordered list of cards — **host only**).
- `PlayArea` (cards with seat-relative positions and `ZIndex`).
- `DiscardPile` (ordered list of cards).
- `ActiveDiscardViewers` (set of player IDs currently browsing the discard pile).
- `PendingCardRequests` (active consent-based random card requests).

### Player
- `PlayerId` (stable internal GUID).
- `Username` (trimmed, 1–16 chars, unique case-insensitively).
- `SeatIndex` (`0..7`).
- `IsHost` (`bool`).
- `ConnectionStatus` (`Connected`, `Disconnected`).
- `SessionToken` (random secret — **host and owning client only**).
- `Hand` (ordered list of cards).

### Card
- `CardId` (internal host-only identifier — **never exposed for hidden cards**).
- `PublicInstanceId` (opaque, non-sequential token used to track card movement/visual instances without revealing identity).
- `Suit` and `Rank`.
- `Location` (`Deck`, `Hand`, `PlayArea`, `Discard`).
- `OwnerPlayerId` (when in `Hand`).
- `IsFaceUp` (`bool` — `false` in `Deck`, `Hand`, mid-drag from hand, or face-down `PlayArea`; `true` in `Discard` or face-up `PlayArea`).
- `ZIndex` (draw ordering in `PlayArea`).
- `NormalizedPosition` (`Vector2` in canonical table space, rotated per client seat — see §9).

A card must have exactly one authoritative location at any given time.

## 5. Networking Protocol, Framing & Card Synchronisation

### 5.1 Framing, Serialization & Threading
- **Message framing:** TCP (`NWConnection`) is a byte stream. Frame every message with a simple length prefix (or `NWProtocolFramer`).
- **Serialization:** Use a flat message envelope DTO (`{ type, stateVersion, payloadJson }`) compatible with Unity's built-in `JsonUtility` to stay zero-dependency and easy to inspect.
- **Main-thread marshalling:** `Network.framework` callbacks run on background DispatchQueues. Enqueue incoming events in a thread-safe queue and drain them inside Unity's `Update()`. Never touch Unity objects directly from native callbacks.

### 5.2 Snapshot-Based State Synchronisation
With at most 54 cards, one authorised view of the entire room is only **~2–5 KB**. Rather than fragile delta-only syncing:
- On every accepted mutation (and on join, reconnect or version mismatch), the host builds and sends a **versioned full per-client snapshot** containing:
  - The public table view (`StateVersion`, `ShuffleSequence`, `DeckCount`, `DeckConfig`, seats, connection status, `ActiveDiscardViewers`, play area, discard pile).
  - **Only that recipient's private hand** (with real `Suit`/`Rank`).
  - Any pending random-card request targeting that player.
- This prevents desync bugs, simplifies reconnection, and keeps the sync code straightforward to read and debug.

### 5.3 Core Action Flows

- **Draw:** Client requests draw → host checks deck non-empty → pops top card → assigns to requester's hand → increments `StateVersion` → broadcasts updated snapshots (only requester sees identity).
- **Deal to another seat:** Same as draw, specifying a valid target `SeatIndex` → identity sent only to the receiving player.
- **Drag Hand → Play area:** Card stays hidden while dragging (no identity broadcast during drag). On drop, client sends destination position + `faceUp` flag (`true` by default, `false` if user selected face-down via hold). Host validates ownership, updates location/position/flag, and broadcasts snapshots (identity included only if `IsFaceUp == true`).
- **Drag Deck → Play area:** Client requests top deck card to play area + position + `faceUp` flag (`false` by default, `true` if user selected face-up via hold). Host moves card and broadcasts snapshots (identity included only if `IsFaceUp == true`).
- **Flip face-down card in Play area:** Client taps face-down card → host validates card is in `PlayArea` and face-down → sets `IsFaceUp = true` → broadcasts snapshots revealing identity.
- **Move / Reposition public card:** Client moves a card in `PlayArea` → host validates card is still in `PlayArea`, updates `NormalizedPosition` and `ZIndex`, broadcasts snapshots.
- **Move Hand → Discard:** Host validates ownership, sets `Location = Discard`, `IsFaceUp = true`, broadcasts snapshots.
- **Retrieve from Discard:** Top card by default; browsing mode sends `StartBrowseDiscard` / `StopBrowseDiscard` so `ActiveDiscardViewers` is visible to everyone while the client inspects and picks any card.
- **Return to Deck:** Host validates card, sets `Location = Deck`, `IsFaceUp = false`, inserts at top (default) or bottom, clears old `PublicInstanceId` correlation, broadcasts snapshots.
- **Shuffle:** Host shuffles **`Deck` strictly on the host**, increments `ShuffleSequence`, and broadcasts updated `DeckCount` + `ShuffleSequence` **only**. **Deck order is never sent to clients.**
- **Gather & Shuffle:** Any player (after UI confirmation) requests reset → host cancels pending card requests, clears `ActiveDiscardViewers`, collects all cards from hands/play area/discard into `Deck` (all `IsFaceUp = false`, fresh opaque instance IDs), shuffles, increments `ShuffleSequence` and `StateVersion`, broadcasts snapshots.
- **Request Random Card:** Client taps another seat → sends `RequestRandomCard(targetPlayerId)` → host creates a pending request and notifies target → target responds `Accept` / `Decline` → on `Accept`, host picks a random card from target's hand (validating target still has ≥1 card), transfers privately to requester, broadcasts snapshots.

## 6. Privacy and Information Security

Private card information must be protected at the networking layer — never rely on hiding cards visually.

- **Deck order:** Never leaves the host.
- **Card IDs:** Never send sequential/deterministic `CardId`s to clients. For hidden cards (hand counts, dragging from hand, face-down play area cards, deck returns), use non-identifying opaque tokens (and regenerate opaque IDs on deck return / shuffle so history cannot be correlated).
- **Transport encryption:** Use TLS/PSK derived from the room code on `NWParameters` so nearby devices cannot sniff private hands off Wi-Fi.
- **Host caveat:** The host device necessarily holds authoritative state in memory. Never log full room state or private hands via `Debug.Log` in production builds.

## 7. Player Identity, Reconnection & Takeover

- Each seat receives a random secret **`SessionToken`** upon join, saved locally by the client for the current room instance.
- **Same-device reconnect:** Client sends its `SessionToken`. Host restores control seamlessly, restores seat and private hand, and sends a full snapshot — **even if the host regenerated the room code while the player was disconnected**.
- **Host seat takeover:** Explicitly **blocked** (no host migration in v1).
- **Non-host takeover (different device, no valid token):**
  1. Host informs client that the username is already in use.
  2. User explicitly confirms takeover on the new device (or picks another username).
  3. Host invalidates the previous `SessionToken`, sends a `"Replaced"` disconnect message to the previous device, issues a new `SessionToken` to the new device, and broadcasts a brief takeover notice to all players.
- Only one active device may control a seat at a time.

## 8. Room Management & Lifecycle

- Host controls: remove player, regenerate `RoomId` (invalidates old code for new joins only), end room.
- **Leave / removal card handling:** When a player leaves voluntarily or is removed by the host, their hand cards are placed **`IsFaceUp = false`** in `PlayArea` near that player's seat coordinates.
- Host may enter and use the table alone while waiting for player #2.
- **Host screen & background handling:**
  - Set `Screen.sleepTimeout = SleepTimeout.NeverSleep` while inside an active room.
  - Brief host backgrounding/calls cause clients to show `"Waiting for host..."` and pause inputs until the host resumes.
  - If the host remains disconnected past a grace timeout (initially 2 minutes, configurable/tunable), the room ends.
- Any player may trigger **Gather & Shuffle** (with UI confirmation).

## 9. User Interface, Layout & Input

- **Portrait 2D UI (`uGUI` Canvas)** using `CanvasScaler` + Safe Area handling so the table fits cleanly across both iPhones and iPads.
- **Input:** Built on the project's existing **New Input System (`com.unity.inputsystem` `1.19.0`)** and `uGUI` `EventSystem` pointer/drag handlers.
- **Seat-relative coordinate mapping:**
  - Store `PlayArea` positions in canonical normalized table coordinates relative to seat angle.
  - When rendering, each client rotates coordinates by its own `SeatIndex` offset so its seat sits at the bottom and piles placed near Player A appear near Player A on every device.
- **Core touch interactions:**
  - Tap card in hand → raise/inspect safely (no single-tap to play).
  - Drag card in hand → reorder within hand, or drag out to play area (hidden mid-drag; face-up on drop; hold for face-down), discard, or deck (top default; hold for bottom).
  - Drag deck → own hand (draw), other seat (deal), or play area (face-down on drop; hold for face-up).
  - Tap face-down card in play area → flip face-up.
  - Tap other player's seat → menu to request random card (target gets Yes/No prompt).
  - Hold discard pile → scrollable browser + table-wide viewing indicator.
  - Hold deck → Shuffle menu.
  - Deck info badge → shows active 8s/9s/10s and Joker count.
  - Gather & Shuffle button → confirmation prompt.
- **Permission/Wi-Fi UX:** Show clear prompts if Wi-Fi is off (*"Turn on Wi-Fi — no internet needed"*) or Local Network permission was denied.

## 10. Proposed Code Organisation

Suggested minimal starting structure (create folders only as needed per milestone):

```text
Assets/
  Plugins/
    iOS/              # Native Swift Network.framework plugin (Milestone 0.5+)
  Scripts/
    Core/             # App lifecycle, NeverSleep, main-thread queue, logging guard
    Cards/            # Card, Deck, DeckConfig (40-card default), shuffle/gather
    Table/            # PlayArea, seat-relative coordinates, DiscardPile
    Players/          # Player, Hand, SessionToken, PendingCardRequest
    Networking/       # ITransport seam, framing, DTOs, snapshot sync, Editor loopback
    Rooms/            # Room state, host actions, join/reconnect/takeover
    UI/               # Portrait uGUI screens, card/seat views, drag & hold gestures
```

Keep scripts focused and readable; avoid unnecessary interfaces or patterns beyond the minimal transport seam.

## 11. Reliability and Edge Cases

The implementation must handle:
- Two players attempting to grab/move the same card simultaneously.
- Simultaneous draws, deals or shuffles (serialised sequentially on host main thread).
- Empty deck.
- Disconnection mid-drag or while a random-card request is pending (cancel pending request cleanly on disconnect).
- Host brief backgrounding, screen-lock attempts and thermal FPS throttling (`adjustIOSFPSUsingThermalState: 1` is active in `ProjectSettings.asset`).
- Host disconnecting permanently / grace timeout expiry.
- Duplicate usernames and blocked host-seat takeover attempts.
- Non-host takeover with `"Replaced"` disconnect sent to old device.
- Reconnection after room-code regeneration (via `SessionToken`).
- Stale/invalid room codes and multiple nearby rooms matching discovery.
- Local Network permission denial and Wi-Fi switched off.
- Reconnection after several minutes.
- Dropped packets / version mismatch (resolved cleanly via latest full snapshot).

## 12. Development and Testing Strategy

### Milestone 0 — Project Foundation
- Confirm baseline, Git hygiene and macOS + Xcode build workflow.
- Set proper iOS bundle identifier (with approval) and add post-build `Info.plist` automation for `NSLocalNetworkUsageDescription` and `NSBonjourServices`.
- Establish minimal folder structure; no unnecessary packages.

### Milestone 0.5 — Offline Networking Spike *(Risk Reduction First)*
- Build a minimal native Swift `Network.framework` (`includePeerToPeer = true`) + Bonjour + TLS/PSK plugin (evaluating Unity `6000.5`'s Swift Xcode project support).
- Test 2 real devices (no internet, no router) exchanging framed messages marshalled onto Unity's main thread.
- Follow immediately with a 4-device check (2 iPhones + 2 iPads), including brief backgrounding and denied-permission UX.

### Milestone 1 — Local Portrait 2D Card Table
- Implement `Card`, 40-card default `Deck`, `Hand`, generous seat-relative `PlayArea` and `DiscardPile` in Portrait `uGUI` (scaled for iPhone & iPad).
- Drag-to-play (no single-tap to play), safe tap-to-inspect, face-down mid-drag hand cards, hand→play (face-up default / hold face-down), deck→play (face-down default / hold face-up), tap face-down→flip face-up, hand reordering.

### Milestone 2 — Deck Rules & Table Actions
- Deck config toggles (8/9/10/Jokers, locked after creation) + deck info badge.
- Shuffle, return top/bottom (touch-friendly hold menu), discard top + hold-to-browse with viewer flag, Gather & Shuffle (with confirmation), deal to seat.
- Privacy-aware state representation and versioned full snapshot DTOs (verified with unit tests or Editor loopback).

### Milestone 3 — Local Multiplayer Integration
- Wire the state engine to the thin transport seam (Editor loopback + iOS `Network.framework`).
- Synchronise all card operations, seat-relative positions, consent-based random card requests and discard viewer indicator.
- Verify at the network layer that private hands, deck order and face-down cards never leak.

### Milestone 4 — Room Management & Multi-Seat Scaling
- Create/join with short room code (TXT/PSK), username validation, host-alone waiting table.
- Responsive Portrait layout up to 8 seats (verified on iPhone & iPad aspect ratios).
- Host permissions (remove player, change room ID, end room) and face-down drop on leave/removal.

### Milestone 5 — Reliability & iOS Lifecycle
- Session tokens, auto-reconnect across room-code changes, non-host takeover (self-confirm + table notice + `"Replaced"` kick) and blocked host takeover.
- `Screen.sleepTimeout = SleepTimeout.NeverSleep`, `"Waiting for host..."` pause UI and grace timeout.
- Wi-Fi-off and Local Network permission-denied guidance.

### Milestone 6 — Polish & Real-World Testing
- Animations, performance, battery and thermal testing.
- Real coffee-shop / congested Wi-Fi test.
- Full 8-device stress test once additional devices are available.

## 13. Technical Risks

- **8-device AWDL radio contention:** `Network.framework` has no hardcoded 8-peer limit, but AWDL shares a single Wi-Fi radio. Congested environments may cause latency spikes or drops; validate early with 4 devices and stress-test with 8 before launch.
- **iOS background suspension:** Leaving the app pauses `NWListener` and can reclaim sockets; mitigated via `NeverSleep`, grace timeout and clear pause UX (still a single point of failure without host migration).
- **Network privacy leaks:** Prevented by keeping deck order host-only, regenerating opaque IDs for hidden cards, encrypting via TLS/PSK, and never logging full state in production.
- **Native plugin / macOS build friction:** Swift plugin compilation and physical-device testing require macOS + Xcode alongside the Windows repo.
- **Touch gesture ergonomics:** Hold-to-choose menus (top/bottom return, face-up/face-down drop) and Portrait 8-seat spacing need early validation on real phone screens.

## 14. Remaining Open Technical Decisions

- Exact Swift integration path in Unity `6000.5` (new Swift Xcode project type vs. traditional Obj-C++/C bridge — validate in Milestone 0.5).
- Exact TLS/PSK cipher and room-code derivation parameters.
- Exact host background grace timeout duration (starting value: 2 minutes).
- Optional lightweight local JSON snapshot on the host for crash recovery (post-MVP or Milestone 5).
- Drag pickup visual feedback (optimistic local drag + snap-back vs. soft lock) and card animations.
- Whether tapping a *face-up* play-area card can flip it back face-down.
- Revisiting single-tap / double-tap to play after real phone testing.
- Multi-card stack dragging (e.g., dragging a 4-card Sueca trick together).

---

**Implementation principle:** Prove offline local networking on 2 real devices early, keep snapshots and data models simple and readable, and validate every milestone on real Portrait touch screens before scaling up.
