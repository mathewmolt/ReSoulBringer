# Soulbringer (2000): "Follow the Dove" / Dove's Eggshells Quest Research

---

## 1. Overview & Levels Involved

The "Follow the Dove" quest (journal title: *Find Dove's Eggshells*, ID `ql006`) spans three game levels:

1. **South Madrigal Square (`southsq`, Code: `SS`, Map: `southsq.map`, Script: `southsq.s`)**
   - **Role:** Quest start and completion turn-in with the seer Melissa (`MEL`) inside her house.
2. **Western Moors (`emoors`, Code: `WM`, Map: `emoor1.map`, Script: `emoors.s`)**
   - **Role:** The dove tracking sequence. The player follows the snow-dove as it flies across waypoints, opens the locked portal door `dobelisk`, and vanishes toward the Sacred Grove.
3. **Sacred Grove / Hex Site (`obelisk`, Code: `HS`, Map: `obelisk.map`, Script: `obelisk.s`)**
   - **Role:** The dove circles the grove entrance and flies into the cave to roost atop the Harbinger statue (`STATUE`). The player loots the item `eggshell` from the statue container and encounters the Obelisk cutscene (`ApproachObelisk`).

---

## 2. Character & Creature IDs

| Script ID | Archetype / Profile | CInfo Name / Title | Model / Asset | Details |
|---|---|---|---|---|
| `P` | `P` | Player Character | `PC1.BIN` / `PCStage1` | The player hero (`chars.s:25`, `cinfo.dat:108`). |
| `MEL` | `mcitizen_melissa` | Melissa | `Melissa` (`mellissa.bin`) | Seer residing in South Madrigal Square (`chars.s:169`, `cinfo.dat:91`). 100 HP, speech prefix `MY`. |
| `DOVE` | *None (Engine Ambient Entity)* | Snow-dove / Pigeon | `data/*.ty7` dove billboards | Special engine-level ambient entity manipulated via dedicated dove commands (`PlaceDove`, `MoveDove`, `CircleDove`, `RemoveDove`) and queried with `FLYING-DOVE`. Not in `cinfo.dat`. |
| `STATUE` | `mstatue_harbinger` | Statue | `Statue` (`silhoett.bin`) | The Harbinger statue inside the cave in Sacred Grove (`chars.s:180`, `cinfo.dat:106`). Acts as the interactive object / container for the eggshell. |

---

## 3. Flags Involved

### Story & Quest State Flags
- `f_DOVE`: Quest active flag. Set when accepting Melissa's request (`southsq.s:350`); enables dove behaviors in `obelisk.s`; cleared upon dove landing at the statue (`obelisk.s:67`).
- `gt_MEL_SAID_DOVE`: Set in `southsq.s:345` to ensure Melissa delivers the quest offer dialogue (`my0014`) only once.
- `gt_MEL_GOT_EGGSHELL`: Set in `southsq.s:357` upon handing over the eggshells to Melissa; marks quest completion.
- `ql006`: Quest log identifier (`QLAdd ql006 qlt006 qlb006` in `southsq.s:351`, `QLRemove ql006` in `southsq.s:358`).
- `f_REMOVED_DOVE`: Set in `emoors.s:487` when the dove finishes its moor route and flies offmap; checked in `obelisk.s:16` to spawn the dove at the Sacred Grove entrance.
- `gt_KILL_THE_DAMN_DOVE`: Set in `obelisk.s:68` once the dove reaches the statue; permanently disables and cleans up the dove across both levels.

### Sequence & Ambient Audio Flags
- `gd_DOVE_FLIGHT`: State machine counter (integer 0–12) tracking the dove's progressive flight across the Western Moors (`emoors.s:246`, `484–736`).
- `gg_SEEN_DOVE`: Set in `emoors.s:706` upon player entering area `edove1` to initiate the first flight; reset in `emoors.s:240`.
- `gg_COO`: Gating flag that enables the periodic dove cooing sound effect (`emoors.s:245, 458`). Cleared whenever the dove is in flight.
- `gg_COO_STATE`: Audio pulse counter (0–8) cycling cooing playback in `emoors.s:7, 1945–1957`.
- `gd_DOVE_CONTROL`: State machine counter (0–4) in `obelisk.s` tracking the dove's flight from the grove entrance into the cave (`obelisk.s:13, 20, 25, 47–65`).
- `gt_PLACED_MEL`: Guard flag in `southsq.s:9` ensuring Melissa is placed once on map entry.
- `gd_APPROACHED_OBELISK`: Set in `obelisk.s:74` when triggering the obelisk lore cutscene.
- `mj_BEEN_TO_HEX`: Story progression flag checked in `obelisk.s:73`.

---

## 4. Waypoints (`p...` positions)

### South Madrigal Square (`levels/southsq/spos.dat`)
- `pMEL_IN_HOUSE`: `(9559, 4199)` — Melissa's standing position inside her house.
- `pTALK_MEL`: Position player approaches to engage Melissa in conversation (`southsq.s:272`).

### Western Moors (`levels/emoors/spos.dat`)
- `pDOVE_START`: `(16740, 46210)` — Dove's initial roosting perch.
- `pDOVE_LAND_1A`: `(14415, 40213)` — Landing branch 1A.
- `pDOVE_LAND_1B`: `(19010, 43156)` — Landing branch 1B.
- `pDOVE_LAND_2A`: `(21628, 36211)` — Landing branch 2A.
- `pDOVE_LAND_2B`: `(18600, 36156)` — Landing branch 2B.
- `pDOVE_LAND_3A`: `(20761, 29958)` — Landing branch 3A.
- `pDOVE_LAND_3B`: `(11266, 31670)` — Landing branch 3B.
- `pDOVE_LAND_4A`: `(9095, 23857)` — Landing branch 4A *(bypassed by developer script edit to avoid flying near the farmhouse)*.
- `pDOVE_LAND_4B`: `(14195, 25801)` — Landing branch 4B.
- `pDOVE_LAND_5`: `(8476, 18584)` — Pre-portal landing position.
- `pDOVE_HEX_EXIT`: `(1660, 19417)` — Position right in front of door `dobelisk`.
- `pDOVE_VANISH`: `(100, 19432)` — Off-map waypoint through the opened doorway where the dove despawns.

### Sacred Grove / Obelisk (`levels/obelisk/spos.dat`)
- `pDOVE_HEX_SITE_ENTRANCE`: `(3058, 7272)` — Entrance point where the dove circles overhead upon entering the level.
- `pDOVE_CAVE`: `(2556, 1305)` — Cave entrance exterior waypoint.
- `pDOVE_INCAVE`: `(6921, 4986)` — Interior spawn point inside the cave.
- `pDOVE_LAND`: `(6724, 284)` — Final roosting perch atop the Harbinger statue.
- `pEFFECT`: `(2496, 2816)` — Visual FX coordinate for `FX_Obelisk` in `ApproachObelisk`.

---

## 5. Trigger Areas (`levels/<map>/areas.dat`)

### Western Moors (`emoors`)
- `edove1`: `(15872, 45056, W: 1792, H: 2048)` — Surrounds `pDOVE_START`; approaching while not in combat triggers the dove to take flight.
- `edove1A`: `(13824, 39680, W: 1280, H: 1280)` — Proximity trigger around `pDOVE_LAND_1A`.
- `edove1B`: `(18432, 42496, W: 1280, H: 1280)` — Proximity trigger around `pDOVE_LAND_1B`.
- `edove2A`: `(20992, 35584, W: 1280, H: 1280)` — Proximity trigger around `pDOVE_LAND_2A`.
- `edove2B`: `(17920, 35584, W: 1280, H: 1280)` — Proximity trigger around `pDOVE_LAND_2B`.
- `edove3A`: `(20224, 29440, W: 1024, H: 1024)` — Proximity trigger around `pDOVE_LAND_3A`.
- `edove3B`: `(10752, 30976, W: 1280, H: 1280)` — Proximity trigger around `pDOVE_LAND_3B`.
- `edove4a`: `(8448, 23296, W: 1280, H: 1280)` — Proximity trigger around `pDOVE_LAND_4A`.
- `edove4B`: `(13568, 25088, W: 1280, H: 1280)` — Proximity trigger around `pDOVE_LAND_4B`.
- `edove5`: `(7936, 18176, W: 1280, H: 1024)` — Proximity trigger around `pDOVE_LAND_5`.
- `edove_end`: `(1536, 18688, W: 768, H: 1536)` — Approach trigger in front of door `dobelisk`.

### Sacred Grove / Obelisk (`obelisk`)
- `obelisk_zone`: `(1536, 1792, W: 2048, H: 2048)` — Triggers the `ApproachObelisk` vignette when approaching the Hex Stone / Obelisk.

---

## 6. Doors, Containers & Level Transitions

- **Door `dobelisk` (`emoors`, pos `(1441, 20022)`):**
  - Locked on game start via `doors.s:93` (`IDoorLocked dobelisk`).
  - Opened via `emoors.s:510` (`RDoorOpen dOBELISK`) when the dove reaches stage 10.
  - Checked via `emoors.s:491` (`DOORSTILL-dOBELISK`) before the dove flies through.
- **Level Teleport `WM_WEST_PATH1` -> `HS_EAST_PATH`:**
  - `tele.dat` trigger at `(512, 18688, W: 256, H: 1536)` in `emoors` behind `dobelisk` teleports the player to `HS_EAST_PATH` in `obelisk`.
- **Statue Container (`levels/obelisk/rtr.dat:4–6` & `data/nwobj.dat:571`):**
  - Model `STATUE` at `(6912, 767)` has RTR action `c_r_eggshell;`.
  - Holds item `eggshell` (archetype `eggshell`, label `eggshell` at `(6905, 1103)`).

---

## 7. Controls & Filters (`AddControl`, `Capture`, `AddFilter`)

- **Melissa's ambient routines (`southsq.s:255–263`):**
  - `Capture MEL cF_MEL_SCATTER1_PICK`
  - `AddControl MEL Capture cF_MEL_SCATTER2_SATTER`
  - `AddControl MEL Capture cF_MEL_GATHER1_PICK`
  - `AddControl MEL Capture cF_MEL_GATHER2_SCATTER`
  - `AddControl MEL Capture cF_MEL_PLACE_HANDS1`
  - `AddControl MEL Capture cF_MEL_PLACE_HANDS3`
  - `SequenceRandomlySelects MEL`
  - `AddFilter MEL FilterToStart`
- **Melissa's dialogue postures:**
  - `Capture MEL cF_MEL_STAND1` (`southsq.s:274`)
  - `Capture MEL cF_MEL_KNEEL1` (`southsq.s:574`)
- **Cutscene gestures on player `P` (`obelisk.s:85, 89`):**
  - `Capture P cM_V6_LOOK_AROUND2_BETTER`
  - `Capture P cM_TALK_QUESTION2`

---

## 8. Full Sequence from Start to Completion in Order

```mermaid
flowchart TD
    A["1. Player talks to Melissa (southsq.s:267 TalkToMel)<br>Selects 'Work' -> Receives quest, f_DOVE set, ql006 added"] --> B["2. Player enters Western Moors (emoors.s:5 SETUP)<br>PlaceDove DOVE pDOVE_START, cooing active"]
    B --> C["3. Player enters area edove1 (emoors.s:703)<br>Dove takes flight -> pDOVE_LAND_1A or 1B (gd_DOVE_FLIGHT = 1 or 2)"]
    C --> D["4. Player approaches edove1A/1B (emoors.s:658)<br>Dove flies to pDOVE_LAND_2A or 2B (gd_DOVE_FLIGHT = 3 or 4)"]
    D --> E["5. Player approaches edove2A/2B (emoors.s:614)<br>Dove flies to pDOVE_LAND_3A or 3B (gd_DOVE_FLIGHT = 5 or 6)"]
    E --> F["6. Player approaches edove3A/3B (emoors.s:569)<br>Dove flies to pDOVE_LAND_4B (gd_DOVE_FLIGHT = 8)"]
    F --> G["7. Player approaches edove4B (emoors.s:532)<br>Dove flies to pDOVE_LAND_5 (gd_DOVE_FLIGHT = 9)"]
    G --> H["8. Player approaches edove5 (emoors.s:514)<br>Dove flies to pDOVE_HEX_EXIT (gd_DOVE_FLIGHT = 10)"]
    H --> I["9. Dove reaches portal door (emoors.s:508)<br>RDoorOpen dOBELISK (gd_DOVE_FLIGHT = 11)"]
    I --> J["10. Player approaches edove_end (emoors.s:490)<br>DOORSTILL-dOBELISK -> MoveDove pDOVE_VANISH (gd_DOVE_FLIGHT = 12)<br>RemoveDove DOVE, Add f_REMOVED_DOVE"]
    J --> K["11. Player teleports to Sacred Grove (obelisk.s:5 SETUP)<br>PlaceDove pDOVE_HEX_SITE_ENTRANCE, CircleDove 256"]
    K --> L["12. Dove flies into cave (obelisk.s:47 DoveStartLogic & 56 DoveFlightLogic)<br>Flies pDOVE_CAVE -> spawns pDOVE_INCAVE -> lands on STATUE at pDOVE_LAND"]
    L --> M["13. Dove lands at statue (obelisk.s:65 DoveLandLogic)<br>Remove f_DOVE, Add gt_KILL_THE_DAMN_DOVE"]
    M --> N["14. Player inspects STATUE (rtr.dat / nwobj.dat)<br>Loots eggshell item from container c_r_eggshell"]
    N --> O["15. Player returns to Melissa (southsq.s:354 TalkToMel)<br>Selects 'Work' -> eggshell removed, gt_MEL_GOT_EGGSHELL set,<br>ql006 removed, +15 XP (xp_MEL_EGGSHELL), +25 Gold"]
```

### Detailed Chronological Step-by-Step

1. **Quest Initiation (`southsq.s:267–363`, `TalkToMel`)**
   - Player speaks to Melissa (`MSG-iMEL`) in South Madrigal Square.
   - Melissa greets the player with `my0011` (`southsq.s:277`).
   - In the choice loop, while `!gt_MEL_GOT_EGGSHELL`, Choice 1 is offered (`AddChoice 1 tx0004` — "Work").
   - Upon selecting Choice 1 without eggshell, Melissa speaks `my0014` (`southsq.s:349`): *"I do have a small task... I require the eggshells from a snow-dove's nest for my work... in the mountains to the west... I will pay you for any eggshells you find."*
   - Flags set: `Add gt_MEL_SAID_DOVE`, `Add f_DOVE`.
   - Quest log entry added: `QLAdd ql006 qlt006 qlb006` (`southsq.s:351`).

2. **Entering the Western Moors (`emoors.s:5–248`, `SETUP`)**
   - Unless `gt_KILL_THE_DAMN_DOVE` is active, while `!f_REMOVED_DOVE`:
     - Spawns the dove at `pDOVE_START` (`PlaceDove DOVE pDOVE_START`, `emoors.s:242`).
     - Enables cooing ambience: `Add gg_COO`, `Set gd_DOVE_FLIGHT 0`.
   - `PigeonCoos` (`emoors.s:1943`) periodically calls `PlayCoo` (`emoors.s:1911`) to play `coo.wav` at the dove's current position.

3. **Chasing the Dove across Western Moors (`emoors.s:452–754`, `DoveControlLogic`)**
   - **Start (Stage 0 -> 1 or 2):** Player enters area `edove1` while not in combat (`!INCOMBAT-P`).
     - Script halts player (`StopC P`), removes cooing (`Remove gg_COO`), plays wing sound (`Pigeon Wings #1.wav` or `#2.wav`), randomly picks:
       - Case 0: `MoveDove DOVE pDOVE_LAND_1A`, `Set gd_DOVE_FLIGHT 1`
       - Case 1: `MoveDove DOVE pDOVE_LAND_1B`, `Set gd_DOVE_FLIGHT 2`
   - **Hop 1 (Stage 1/2 -> 3 or 4):** Player reaches `edove1A` (if 1) or `edove1B` (if 2).
     - Wing sounds play; dove flies to `pDOVE_LAND_2A` (stage 3) or `pDOVE_LAND_2B` (stage 4).
   - **Hop 2 (Stage 3/4 -> 5 or 6):** Player reaches `edove2A` or `edove2B`.
     - Wing sounds play; dove flies to `pDOVE_LAND_3A` (stage 5) or `pDOVE_LAND_3B` (stage 6).
   - **Hop 3 (Stage 5/6 -> 8):** Player reaches `edove3A` or `edove3B`.
     - Wing sounds play; script directs dove to `pDOVE_LAND_4B` and sets `gd_DOVE_FLIGHT 8` (skips 4A).
   - **Hop 4 (Stage 7/8 -> 9):** Player reaches `edove4B`.
     - Wing sounds play; dove flies to `pDOVE_LAND_5` (stage 9) near the mountain grove passage.
   - **Hop 5 (Stage 9 -> 10):** Player reaches `edove5`.
     - Wing sounds play; dove flies to `pDOVE_HEX_EXIT` (stage 10) in front of door `dobelisk`.

4. **Opening the Door to Sacred Grove (`emoors.s:508–512`)**
   - At stage 10, the dove activates the door: `RDoorOpen dOBELISK` (`emoors.s:510`) and increments `gd_DOVE_FLIGHT` to 11.
   - When player enters `edove_end` and `DOORSTILL-dOBELISK` is true:
     - Dove flies through the doorway: `MoveDove DOVE pDOVE_VANISH` (`emoors.s:495`).
     - Increments `gd_DOVE_FLIGHT` to 12.
   - At stage 12, dove is cleaned up in this level: `RemoveDove DOVE`, `Remove gd_DOVE_FLIGHT`, `Add f_REMOVED_DOVE` (`emoors.s:485–487`).

5. **Following into Sacred Grove (`obelisk.s:5–70`)**
   - Player walks through the open door into the teleport trigger `WM_WEST_PATH1` -> arrives at `HS_EAST_PATH` in `obelisk`.
   - In `obelisk.s:SETUP`:
     - Because `f_DOVE` and `f_REMOVED_DOVE` are true, it spawns the dove:
       - `PlaceDove DOVE pDOVE_HEX_SITE_ENTRANCE` (`obelisk.s:18`)
       - `CircleDove DOVE pDOVE_HEX_SITE_ENTRANCE 256` (`obelisk.s:19`)
       - `Add gd_DOVE_CONTROL`
   - **`DoveStartLogic` (`obelisk.s:47`):**
     - When `gd_DOVE_CONTROL = 1`, calls `MoveDove DOVE pDOVE_CAVE` toward the cave entrance.
   - **`DoveFlightLogic` (`obelisk.s:56`):**
     - Once `gd_DOVE_CONTROL = 3` and `!FLYING-DOVE`:
       - `RemoveDove DOVE`
       - `PlaceDove DOVE pDOVE_INCAVE` (spawns dove inside the cave)
       - `MoveDove DOVE pDOVE_LAND` (flies toward the statue)
   - **`DoveLandLogic` (`obelisk.s:65`):**
     - Once `gd_DOVE_CONTROL = 4` and `!FLYING-DOVE`:
       - Dove has arrived at the nest atop the statue.
       - `Remove f_DOVE`, `Add gt_KILL_THE_DAMN_DOVE` (quest route complete).

6. **Retrieving the Eggshell (`rtr.dat`, `nwobj.dat`)**
   - Player enters the cave and interacts with the Harbinger statue (`STATUE`).
   - The statue's RTR click trigger `c_r_eggshell;` opens the container, granting item `eggshell` (`"Doves egg shell"`).
   - *(Optional/Adjacent)*: Approaching the Hex Stone outside triggers `ApproachObelisk` (`obelisk.s:73`), awarding `xp_OBELISK` (25 XP).

7. **Quest Turn-in & Rewards (`southsq.s:354–362`)**
   - Player returns to South Madrigal Square and speaks to Melissa (`TalkToMel`).
   - Player selects Choice 1 ("Work").
   - Condition `POS-P-eggshell` is met:
     - `DeleteObjectsInBackpackWithID P eggshell` (`southsq.s:356`)
     - `Add gt_MEL_GOT_EGGSHELL` (`southsq.s:357`)
     - `QLRemove ql006` (`southsq.s:358`)
     - `AwardEP xp_MEL_EGGSHELL` (+15 XP, defined in `xp.s:51`)
     - `Gold+ P 25` (+25 gold coins, `southsq.s:360`)

---

## 9. Script Commands & Conditions Coverage

Every script command and condition atom utilized across the quest scripts, cross-referenced against `docs/mechanics/scripting-coverage.md`:

### Conditions

| Atom / Condition | Status in `scripting-coverage.md` | Notes & Section |
|---|---|---|
| `flag` (e.g. `f_DOVE`, `gg_COO`) | **Implemented** | C2 line 76 (2,008 uses in shipped scripts). |
| `flag=` (e.g. `gd_DOVE_FLIGHT=10`) | **Implemented** | C2 line 79 (266 uses). |
| `flag>` (e.g. `gg_COO_STATE>8`) | **Implemented** | C2 line 95 (21 uses). |
| `MSG-` (`MSG-iMEL`) | **Implemented** | C2 line 78 (311 uses). Consumed on match. |
| `INAREA-` (e.g. `INAREA-P-edove1`) | **Implemented** | C2 line 80 (209 uses). Evaluates against `areas.dat`. |
| `ONESEC` | **Implemented** | C2 line 81 (137 uses). Strict 1000 ms pulse. |
| `HALFSEC` | **Implemented** | C2 line 92 (32 uses). Strict 500 ms pulse. |
| `POS-` (`POS-P-eggshell`) | **Implemented** | C2 line 82 (124 uses). Inventory presence check. |
| `DOORSTILL-` (`DOORSTILL-dOBELISK`) | **Implemented** | C2 line 105 (3 uses). True when door motion has ceased. |
| `MENUEXIT` | **Implemented** | C2 line 88 (61 uses). Evaluated in dialogue choice loops. |
| `INCOMBAT-` (`!INCOMBAT-P`) | **Partial** | C2 line 87 (71 uses). Rebuild approximates with attack AI state. |
| `FLYING-` (`!FLYING-DOVE`) | **Missing** | C2 line 106 (3 uses). Original query at 0x5f12b0; rebuild currently returns false. |
| `SETUP` / `FALSE` | **Implemented** | Built-in vignette kinds. |

### Commands

| Command | Word Count | Status in `scripting-coverage.md` | Notes & Section |
|---|---|---|---|
| `Add` | 2 | **Implemented** | C3 line 129 (1,202 uses). Sets a script flag. |
| `AddChoice` | 3 | **Implemented** | C3 line 132 (395 uses). Adds dialogue choice entry. |
| `AddTo` | 3 | **Implemented** | C3 line 135 (141 uses). Increments integer variable/flag. |
| `AwardEP` | 2 | **Implemented** | C3 line 136 (154 uses). Awards experience points. |
| `camcut` | 2 | **Implemented** | C3 line 141 (210 uses). Static camera positioning. |
| `Capture` | 3 | **Implemented** | C3 line 144 (497 uses). Plays motion capture clip. |
| `ClearChoices` | 1 | **Implemented** | C3 line 146 (65 uses). Clears choice menu buffer. |
| `DeleteObjectsInBackpackWithID` | 3 | **Implemented** | C3 line 151 (58 uses). Removes quest item from backpack. |
| `GetChoice` | 2 | **Implemented** | C3 line 168 (57 uses). Displays choices and waits for selection. |
| `Gold+` | 3 | **Implemented** | C3 line 170 (13 uses). Adds gold to character inventory. |
| `IDoorLocked` | 2 | **Implemented** | C3 line 175 (85 uses). Locks door initially. |
| `LogOff` / `LogOn` | 1 | **Implemented** | C3 lines 178–179 (10 uses each). Disables/enables script logging. |
| `MoveCDir` | 3 | **Implemented** | C3 line 185 (292 uses). Moves person facing target waypoint. |
| `PlaySFXPosid` | 3 | **Implemented** | C3 line 275 (53 uses). Plays 3D positional sound effect. |
| `QLAdd` | 4 | **Implemented** | C3 line 194 (101 uses). Adds quest journal entry. |
| `QLRemove` | 2 | **Implemented** | C3 line 196 (60 uses). Marks quest completed. |
| `RDoorOpen` | 2 | **Implemented** | C3 line 201 (18 uses). Opens rotating/sliding door. |
| `Remove` | 2 | **Implemented** | C3 line 203 (454 uses). Clears script flag. |
| `ResetChoice` | 1 | **Implemented** | C3 line 205 (63 uses). Resets dialogue menu selection. |
| `RunS` | 2 | **Implemented** | C3 line 208 (372 uses). Calls script subroutine block. |
| `Say` | 2 | **Implemented** | C3 line 276 (677 uses). Spoken dialogue with subtitle & portrait. |
| `Set` | 3 | **Implemented** | C3 line 209 (354 uses). Assigns variable/flag value. |
| `StopC` | 2 | **Implemented** | C3 line 220 (67 uses). Halts character movement. |
| `UnDrawSwordRemember` | 1 | **Implemented** | C3 line 224 (55 uses). Sheathes weapon before conversation. |
| `UUComplete` | 2 | **Implemented** | C3 line 228 (501 uses). Blocks until motion/character finishes. |
| `Widescreen` | 2 | **Implemented** | C3 line 235 (532 uses). Toggles letterbox cinematic mode. |
| `AddControl` | 3, 4 | **Partial** | C4 lines 242–243. SetScriptFlagControl / DelayControl / TDCapture bound; idle fidget controllers ignored. |
| `AddFilter` | 3 | **Partial** | C4 line 250. Only `CompletesOnSightOfPlayer` bound; `FilterToStart` ignored. |
| `PlaceC` | 3 | **Partial** | C4 line 271. Bound for hero and active NPC slot; peaceful NPC placement deferred. |
| `CircleDove` | 4 | **Missing** | C5 line 305 (1 use: `obelisk.s:19`). Ambient creature AI not modelled. |
| `FX_Obelisk` | 2 | **Missing** | C5 line 349 (1 use: `obelisk.s:82`). Visual effect not drawn. |
| `MoveDove` | 3 | **Missing** | C5 line 385 (12 uses: `emoors.s`, `obelisk.s`). Ambient creature movement not modelled. |
| `PlaceDove` | 3 | **Missing** | C5 line 393 (3 uses: `emoors.s`, `obelisk.s`). Ambient creature spawning not modelled. |
| `RemoveDove` | 2 | **Missing** | C5 line 402 (6 uses: `emoors.s`, `obelisk.s`). Ambient creature despawn not modelled. |
| `SequenceRandomlySelects` | 2 | **Missing** | C5 line 410 (225 uses). ai.dll character controller not modelled. |
