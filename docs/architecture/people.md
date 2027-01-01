# People

This page covers character-to-character interactions outside DPS, facial and gesture expressions, nameplate statuses and Honorific titles, and local GPose or own-actor staging. It builds on the frame loop, `Scene`, hooks, and unload table in [core.md](core.md), pair state and sync in [pairs.md](pairs.md), UI chrome in [windows.md](windows.md), arm/skin/stance/kissing solvers in [body.md](body.md), prop/phone rendering in [props-and-phone.md](props-and-phone.md), and DPS pipelines in [dps.md](dps.md).

All frame lists (`Tick`, `Bones`, `Drawn`, `UiFirst`, `UiTurnOff`, `UiOff`, `UiOn`, `UiLast`) run on the game's thread (see [core.md](core.md#the-frame)). Only work started through `Background`, `FilesAhead`, or Penumbra's resolve callback runs off it.

```mermaid
flowchart LR
    Plugin["Plugin / Frame / Unload"] --> Input["Interaction & Grabbing"]
    Plugin --> Walk["Leading & Following"]
    Plugin --> Leash["Leashes, Balloons & Carry"]
    Plugin --> Social["Fight, Hug & PairEmotes"]
    Plugin --> Expr["Signs & Faces"]
    Plugin --> Staging["Actors & GposeSession"]
    Plugin --> Labels["CharacterStatus & HonorificTitle"]
    Input --> Body["Holds, HandSlots & HandPoser"]
    Walk --> Own["OwnObjects & HeldPlayers"]
    Leash --> Models["PropModels, StandIns & LooseModels"]
    Expr --> Body
    Staging --> Own
```

## Grabbing, pulling, and breast grabs

Grabbing lets the local player (or a controlled own actor or GPose puppet) aim at nearby characters with the mouse, lock hands onto body zones or skin vertices, drag elbows, and run two-handed breast motion (`GrabTits`). Surface leaning and kissing also begin in this pass before handing off to `Leaning` and `KissControls` (see [body.md](body.md)).

| Class | File | Role |
|---|---|---|
| `Interaction` | `source/Interaction.cs` | Reads grab, group, slide, hand, and kiss keys; gates grabs; runs the overlay pass. |
| `Grabbing` | `source/Grabbing.cs`, `source/HoldElbow.cs` | Owns grab overlay, drag state (`Press`), elbow drags, slap dispatch, and GPose hand swap. |
| `GrabCircles` | `source/GrabCircles.cs` | Projects valid `ZoneDef` targets on nearby characters, scaled by distance and body size. |
| `GrabMesh` | `source/GrabMesh.cs` | Picks skin vertices under the cursor, caches slide picks, and detects `MeetMouse` hand meets. |
| `MouseOwner` | `source/MouseOwner.cs` | Arbitrates exclusive single-handle drags (`TryTake`) against per-hand-button drags (`TryTakeByHand`). |
| `ElbowPulls` | `source/ElbowPulls.cs` | Tracks dragged elbow angles and angular clamps for held and sign arms. |
| `HandSlots` | `source/HandSlots.cs` | Holds the two `HandHold` slots for the player, a pair, or an own actor. |
| `GrabTits`, `GrabbedBreasts`, `BreastShape` | `source/GrabTits.cs` | Drives two-handed breast motion (Squeeze, Rotate, Pull, Bounce), front-vertex lookup, and breast climax triggers. |
| `TouchPresets` | `source/TouchPresets.cs` | Saved touch and grab tuning presets. |

**Flow:** In `UiOn` step `interaction`, `Actors.UpdateInteractionAs` runs `Interaction.Update` for either the player or the controlled actor, swapping `Grabbing.SwapPress` so actor drags stay separate. `Interaction.GrabKeys` checks `GrabAllowed` and routes kiss input (`KissKey`, or `GroupKey` while `KissMode` is on) to `KissControls.UpdateKissInput`. Surface leaning (`Lean`) takes the mouse via `MouseOwner.TryTakeByHand` so it never steals single-handle drags, and releases through `MouseOwner.HandLetGo`.

For active grab input, `Grabbing.UpdateGrabOverlay` builds target circles via `GrabCircles`, resolves skin hits via `GrabMesh`, and writes `HandHold` entries into `Holds.ActingNow.Hands` (`HandSlots`). `HandPoser` then poses the arms in `Bones` step `hands`.

A skeleton can have the bones of a shaft with nothing drawn on them. `ShaftToGrab` (`PenisMeasure.cs`) says whether one is drawn. Without one, `GrabCircles` has no circle for it, nor for balls their skin doesn't have. A flaccid one, or one in a cage (`HandGrips.Flaccid`), has no shaft grip: with hands on it's touched as any skin, and a slap on it still swings it. `ShaftsSeen` gives the bone lists with the drawn one first, since a skeleton has the erect one's bones either way.

`LooseChains` offers hair pulls on parts of locks that clear the head in its drawn pose. The hair mesh and fallback circles both use this clearance. `Grabbing` keeps close hair available for ordinary touch when using hands, even if a nearby lock's circle overlaps it.

In `UiOn` step `tits hands`, `GrabTits` adopts two breast holds (or places both hands onto `BreastShape.GrabTitsFrontVertex`), cycles breast motion, publishes active pairs to `GrabbedBreasts` for `FaceReasons`, and emits `"gt"` via `Climaxes` (`GrabTitsState`). Pressing the climax heart signals a pair over sync or starts `Climaxes.StartSolo` and milk jets on a local target.

**Lifetime:** Constructed in `Plugin.cs`. Steps in `UiOn` (`interaction`, `tits hands`, `sign handles`) and `Bones` (`free elbows`, `hands`, `free elbows seen`). Cleared via `Grabbing.ForgetGrabPress` and the `let go`, `hands`, and `character effects` rows in `Unload.cs`.

**Failure modes and guards:** Skipped when `Fight.Down`, `PassedOut.Me`, or another `MouseOwner` handle owns the pointer. `GrabCircles` skips hidden NPC copies and enforces `LalaGuard` on adult zones. Incoming `"gt"` packets targeting the local player require `Consents.PairTouchAllowed`, reject `PassedOut`, and require `Consents.DpsOkFrom` before starting a solo climax.

**Test suites:** `HandSet`, `HandDps`, `ElbowDrag`, `HandleScreen`, `OverlayGate`, `FrameSteps`, `Contracts`.

## Choking

Somebody is taken by the throat with the mouse, and both bodies are posed for it as a whole. It is not a hand resting on skin: the hands, the holder's stance and the held one's neck, arms and legs are one hold of APE's (`Ape.Holding.ThroatHold`).

| Class | File | Role |
|---|---|---|
| `Chokes` | `source/Chokes.cs` | Who holds whom, whether it counts, what it costs, struggling, and what's told of it. |
| `ChokeRules` | `source/ChokeRules.cs` | Who may hold your throat, reached as `Consents.Choke`. |
| `ChokeSaid` | `source/ChokeSaid.cs` | What a pair says of theirs. |
| `ThroatTold`, `ThroatShow` | `source/ThroatShow.cs` | One hold as told, and as it's seen: it comes and goes smoothly. |
| `ThroatPoser` | `source/ThroatPoser.cs` | Poses the two. |
| `ThroatArms` | `source/ThroatArms.cs` | Your hands that are round a throat, and take nothing else. |
| `ThroatGhost` | `source/ThroatGhost.cs` | Your hands shown on the throat before it begins: the hand previews' own ghost, in the ring's colour. With hand previews off there's only the ring. |
| `HeldBody` | `source/HeldBody.cs` | One skeleton read from the game's pose and written back whole. |
| `ChokedFace` | `source/ChokedFace.cs` | The held one's face. |
| `Breath` | `source/Breath.cs` | How much breath you've left, and how your screen looks for it. |
| `ThroatReach` | `source/ThroatReach.cs` | The ring, the click, the wheel and the lift. |
| `ChokeDial`, `HoldDial`, `HoldCross` | `source/ChokeDial.cs`, `source/HoldDial.cs`, `source/HoldCross.cs` | Your own side with the ways out, the dial both sides have, and the cross that ends it. |

**Flow:** With the choke key held, `ThroatReach` draws a ring round each throat in reach. A press inside it is `Chokes.Take`: `"thr"` is told, and the held one's plugin asks them. `Chokes.Update` (`UiOn` step `chokes`) shows a hold only once whoever's held takes it (`ChokeRules.Accepted` for you, their `"chk"` for a pair), on every screen alike. The wheel squeezes, the mouse moved up lifts. Both take from `Breath`, and with none left `PassedOut` lets you go down, if passing out is on.

`ThroatPoser.Pose` is the first step that poses in the bone update, so it starts from the game's pose and nothing of ours is in that. `ThroatPoser.Drawn` notes how the bones were drawn in the end. The game doesn't pose everybody in each frame, and without that note a pose that's still ours would be taken for the game's and changed again. The arms in the hold are its own (`Body.ThroatHas`): the holder's one or both, and both of whoever's held. `HandPoser` leaves those alone. With one hand at the throat the other is free: it rests, grabs and slaps as ever, put on after the hold by `HandsUnseen.BesideThroat`, the arm alone, without turning or bending the body. Which of your hands are taken is in `Holds.Throat`, and grabbing, props and the phone ask there. No crouch or bow goes on top of a hold (`Stances`). Whoever was crouched or turned to a grab comes out of it smoothly (`HeldBody.Begin`).

**Ending it:** Space struggles (`Chokes.Struggle`): enough pulls and they have to let go, and may try again two seconds later. The cross (`Chokes.GetFree`) refuses everybody who has you, ticked or not. The let go key and STOP ALL end yours on others.

**Failure modes and guards:** 18+ (`AdultOptions`): with those options hidden a question gets a no by itself and none of yours begins. Whoever is ticked stays allowed, and the way out stays on the screen. Lalafell never take part. No default for everybody exists, and no other permission covers it. In GPose no breath is lost. A version before this one squeezed with a resting hand and said so with the hand (`"sq"`): that's still heard as a hold. It never says yes to one of ours.

**Test suites:** `Chokes`, `PassedOut`, `Contracts`, `AdultOptions`, `FrameSteps`, `StopAll`.

## Slaps

Slaps turn quick grab-button clicks into wind-up and strike swings with spring impulses, flesh jiggles, rings, and slap audio, returning locked hands afterward.

| Class | File | Role |
|---|---|---|
| `SlapQueue` | `source/SlapQueue.cs` | Queues at most one waiting slap per hand until that arm is free. |
| `SlapSwing` | `source/SlapSwing.cs` | Advances pre-hit and post-hit arm trajectories via `ArmPlacer.Strike` and `StrikeMoves`. |
| `SlapImpacts` | `source/SlapImpacts.cs` | Applies spring recoil, queues `slapsFelt` for `Jiggles`, notes toy hits, draws rings, plays audio. |
| `SlapBack` | `source/SlapBack.cs` | Returns hand-locked holds to their prior grab spot after a slap finishes. |

**Flow:** A short click in `Grabbing` enqueues a strike in `SlapQueue`, and `Grabbing.SlapsWaitingTick` releases waiting clicks once the arm clears. `SlapSwing` drives the swing during `Bones` step `hands`. At impact, `SlapImpacts` triggers springs, jiggles, `OwnToys.ToyHitNote`, rings, and audio, and sends slap events to pairs. `SlapBack` restores locked holds in `UiOn` step `slap back`.

**Lifetime:** Owned by `Grabbing` and `HandPoser`. Steps in `UiOn` (`interaction`, `slap back`) and `Bones` (`hands`). Queued slaps clear in the `slaps waiting` row of `Unload.cs`.

**Failure modes and guards:** Refused or stale queued clicks drop silently without cancelling the opposite hand's slap. Chest turn per frame is bounded when alternating hands strike rapidly.

**Test suites:** `SlapQueue`, `Impact`, `HandSet`, `HandDps`.

## Fights and sparring

Fights provide melee brawling between consenting pairs or solo sparring against an own actor or the dev `TestCopy`, with HP bars, blocks, stagger, and knockdown falls.

| Class | File | Role |
|---|---|---|
| `Fight` | `source/Fight.cs`, `source/FightPose.cs`, `source/FightDraw.cs`, `source/FightRound.cs` | Owns fight state, key interception (`FightKeysTick`), bone posing (`ApplyFight`), HUD drawing, and KO helpers. |
| `FightRules` | `source/Fight.cs` | Pure damage, stamina, block, and KO rules. |
| `FightData` | `source/FightData.cs` | Bone tables for swings, blocks, flinches, stagger, and falls (cached in `Rig.Fight`). |
| `FightSparring` | `source/FightSparring.cs` | Local sparring opponent driver (own actors do not hit back; `TestCopy` can hit back when toggled). |
| `FightWindow` | `source/FightDraw.cs` | Runs `UpdateFight`, invitations, overhead HP bars, floating damage numbers, fight bar, and KO prompt. |

**Flow:** `/slappy fight` or `FightWindow` sends an invitation over `"fg"`, or starts local sparring with `Fight.FightSpar`. While active, `Tick` step `fight keys` (`Fight.FightKeysTick`) intercepts combat keys and blocks movement while staggered or down. `UiOn` step `fight` advances timers, sparring AI, and HUD overlays, while `Bones` step `fight: pose` writes combat and knockdown poses onto the skeleton.

**Lifetime:** Constructed in `Plugin.cs`. Steps in `Tick` (`fight keys`), `UiOn` (`fight`), and `Bones` (`fight: pose`). Ended by the `fight` row in `Unload.cs` (`TurnedOff`), logout, and automatically on duty, PvP, combat, or GPose entry.

**Failure modes and guards:** Blocks grabbing and pair emotes while `Fight.Active` or `Fight.Down`. Drops cleanly if the opponent leaves presence or stops syncing.

**Test suites:** `Sparring`, `Impact`, `Contracts`, `StopAll`, `Gone`.

## Holding hands, leading, following, companions, and tail drag

Holding hands joins two characters' arms in side-by-side or face-to-face poses and lets whoever last pressed a movement key lead the other. Leading moves NPCs and local actors directly (swapping distant NPCs to local copies via `Companions`), while synced pairs walk themselves through `Following` and `Walker`.

| Class | File | Role |
|---|---|---|
| `HoldHandsKey` | `source/HoldHandsKey.cs` | Key-triggered hand-holding (`SideToward`), chain pickup, and calling a pair closer. |
| `HandInHand` | `source/HandHolding.cs` | Maintains hand-in-hand links, slot swaps (`SwapHoldSlots`), and chain swaps (`"hsw"`, `"hswn"`). |
| `HoldPoses`, `HoldPoseData` | `source/HoldPoses.cs`, `source/HoldPoseData.cs` | Side and face-to-face pose tables, GPose scene holds, and sync (`"hps"`, `"hpa"`, `"hpp"`). |
| `HoldMoves` | `source/HoldMoves.cs` | Where two joined hands meet, moved by either of them (`HandMoves` setting, `"hnm"`): the last one to do so has it, both hands go together, and it's mirrored for your other hand. In the ways with a hand on the other's body each hand goes by itself. |
| `HoldHandsWindow` | `source/HoldHandsWindow.cs` | Controls pose selection, slot swap, and hand nudge. |
| `Leading` | `source/LeadWalk.cs`, `source/LeadSwap.cs`, `source/HandHolding.cs`, `source/HoldHandsWindow.cs` | Places led NPCs/actors/copies inside `HeldPlayers.Placing()`, claims lead (`ClaimLead`), drives `LedAnimation`, writes `"hnd"`. |
| `Following`, `LeadInfo` | `source/WalkWithPair.cs`, `source/FollowNatural.cs`, `source/LeadSwap.cs` | Reads leader telemetry, applies optional delayed following (`LateLead`), and emits `WalkOrder`. |
| `Walker`, `StandardMovement`, `StillCamera`, `LentSetting` | `source/Walker.cs`, `source/WalkJumps.cs`, `source/StandardMovement.cs`, `source/StillCamera.cs`, `source/LentSetting.cs` | Hooks the game's movement-input function (`WalkDetour`), plans jumps (`PlanJump`), and switches Legacy/Standard movement and the game's camera auto-adjustment while we move you: both by `LentSetting`, which writes down whose it was and puts it back. |
| `WalkSync` | `source/WalkWithPair.cs`, `source/LeadSwap.cs` | Writes and receives `"l"`, `"lc"`, `"me"`, and `"fwt"` using `Pairs`. |
| `Companions`, `CopyLooks` | `source/Companions.cs`, `source/CopyLooks.cs` | Spawns client copies (`NpcClone`) when led targets leave range, links Penumbra looks, and hides original nameplates. |
| `TailDrag`, `PairHolds` | `source/TailDrag.cs`, `source/LeadSwap.cs` | Grips a target's tail D-bone, uses Carry consent, and leads the victim walking backward. |

**Flow:** Pressing the hold-hands key (`UiOn` step `hold hands key`) or grabbing a hand creates a hand-in-hand hold. When the local player moves, `Leading.ClaimLead` increments `"lc"` and `UiOn` step `lead` places led targets inside `using (heldPlayers.Placing())` so `HeldPlayers` hooks suppress server position/rotation overwrites. If a led NPC leaves its native range, `Companions` spawns a client copy through `OwnObjects`, links its Penumbra look (`CopyLooks`), and hides the original nameplate (`HiddenNamePlates`).

When a synced pair leads instead, `Following` (`UiOn` steps `walk with pair`, `being led`, `late hands`) computes a `WalkOrder` (optionally delayed by `LateLead` in `source/LateLead.cs`) and passes it to `Walker`. `Walker.StartHook` hooks the game's movement-input function (`WalkDetour` via `walkHook` and `RmiWalkDelegate`), steers while yielding to fresh user input, plans ledge/gap jumps (`source/WalkJumps.cs`), and switches Legacy movement to Standard via `StandardMovement`.

`HoldPoses.Tick` updates pose state in `UiOn` step `hold pose`, and `HandPoser` applies it in `Bones` step `hands`. `TailDrag` (`UiOn` step `tail drag`) grips the tail D-bone, marks the hold with `TailDrag` (`"td"` in hand sync), and waits for Carry consent.

**Lifetime:** Constructed in `Plugin.cs`. Steps in `UiOn` (`hold hands key`, `hold pose`, `hold hands window`, `tail drag`, `lead`, `being led`, `late hands`, `walk with pair`, `standard movement`) and `UiOff` (`legacy movement back`). `Unload.cs` runs `walk hook`, `legacy movement`, `held people`, `hold hooks`, `led`, `led and copies`, and `being led`.

**Failure modes and guards:** `Walker` restores Legacy movement on turn-off, logout, unload, or error. `TailDrag` stops on GPose entry (`GposeSession.GposeEnter`) so the hand is not left stuck on a tail. Mutual leashing or leading deadlocks are rejected before attaching.

**Test suites:** `Movement`, `Hooks` (`HeldInPlace`), `OwnObjects`, `PluginStarts`, `PassedOut`, `Gone`, `StopAll`, `Contracts`.

## Through a door after somebody

Off by default (`Settings.FollowThroughDoors`), and both of you need it on. Whoever leads you by the hand, a leash, a carry or the tail goes through a door, over a line, into a ward or by a shard: your character walks there, picks the same way in the game's menu, walks up to them on the other side, and whoever held on takes hold again.

| Class | File | Role |
|---|---|---|
| `Trips` | `source/Trips.cs` | The steps of the frame: `Ahead` before the connection is looked after, `After` before the walking. |
| `TripLead`, `TripTook` | `source/TripLead.cs`, `source/TripTook.cs` | While you lead somebody: which doors are near. Once you've come out, which one it was, told to those you led. |
| `TripFollow` | `source/TripFollow.cs` | Hears it, checks it against your own game, walks, clicks once, waits for the loading. |
| `TripMenus`, `TripTexts` | `source/TripMenus.cs`, `source/TripTexts.cs` | Answers the game's menus: only lines and questions known from the game's own tables, in its language. |
| `TripDoors`, `TripSheets` | `source/TripDoors.cs`, `source/TripSheets.cs` | What there is around you and what the game's tables say of it. Ways that cost anything are left out. |
| `TripAgain`, `TripTies` | `source/TripAgain.cs`, `source/TripTies.cs` | How the two of you were joined, and taking hold of each other again just so. |
| `Trip`, `TripRules`, `TripWords` | `source/Trip.cs`, `source/TripRules.cs`, `source/TripWords.cs` | What a trip is, which there can be, and how one is told. |

**Flow:** `TripLead.Going` keeps the connection open through the loading screen and has the server think you are where you were (`HereSaid`), because it passes messages on only within an area. The trip goes to each one led as one of the server's small messages and to nobody else, never in the state everybody gets. Then the server hears of the new area. `TripFollow.Goal` is what `Following` walks to.

**Failure modes and guards:** Taken only from whoever led you within the last 35 seconds, from where they left, for a door your own game has near you. A step of yours, Escape, letting go of everything, a fight, a duty, crafting or GPose ends it. A menu that was open before is never touched. A menu without the line wanted is shut and you're told. A yes for this once goes along only for what the two of you were at, and never for anything 18+ (`OnceAlong`).

**Test suites:** `Trips`, `Contracts`, `FrameSteps`, `StopAll`.

## Leashes, balloons, and stand-ins

Leashes attach a simulated rope or cuff model from a holder's hand to up to six targets (players, NPCs, minions, or own actors), with consent, yanks, custom skin-spot clipping, and a balloon mode that floats targets overhead.

| Class | File | Role |
|---|---|---|
| `LeashHands` | `source/LeashHands.cs` | The hand a leash is in and its elbow, as its owner has moved them (`LeashHands` setting, `"lhe"`). |
| `Leashes`, `LeashArms`, `LeashRopes` | `source/Leash.cs`, `source/LeashGPose.cs`, `source/LeashNipple.cs`, `source/Balloon.cs` | Owns active and GPose leashes (`LeashLine`), arm posing, and Verlet rope simulation. |
| `LeashCommands` | `source/LeashWindow.cs`, `source/Balloon.cs`, `source/HoldHandsKey.cs` | Owns `/slappy leash`, `/slappy balloon`, `AttachLeash`, and its private `LeashWindow` and `LeashPickWindow`. |
| `LeashReach`, `LeashYanks` | `source/Leash.cs` | Drives clip-on reach (`StartLeashReach`, `UpdateLeashReach`), kneeling, and yanks (`TriggerYank`). |
| `LeashPoints`, `LeashTune` | `source/LeashPoints.cs` | Resolves throat, crotch, nipple, plug, cuff, shaft-ring, and minion anchors. |
| `LeashMouse`, `SkinSpotPicker` | `source/LeashSpot.cs`, `source/LeashNipple.cs`, `source/LeashPets.cs` | Handles Ctrl/Alt click-to-clip, body/clamp/minion spot picking, and camera zoom lock (`CameraZoom`). |
| `LeashSync`, `Consents` | `source/LeashSync.cs`, `source/LeashConsent.cs` | Wire state (`"ll"`, `"lm"`, `"lkb"`, `"lsc"`, `"lt"`, `"lo"`, `"lks"`, `"yk"`, `"ykt"`) and consent (`"lk"`, `"ln"`, `"lx"`). |
| `Balloons` | `source/Balloon.cs` | Lifts drawn root/skeleton overhead in `Bones` step `balloon`; `Companions.DespawnFloatedOff` cleans floated-off NPCs (`balloons off`). |
| `LookKeys`, `StandIns`, `StandInLooks`, `StandInsFrame`, `LookMaterials`, `LooseModels` | `source/LookKeys.cs`, `source/StandIns.cs`, `source/StandInLooks.cs`, `source/StandInsFrame.cs`, `source/LookMaterials.cs`, `source/LooseModels.cs` | Look keys (`"type/skin|rrggbb"`), Penumbra collections, generated `.mtrl` files, and weapon-slot or stand-in rendering. |

**Leash types (`LookKeys.LeashTypes`):**

| Type ID | Anchor (`LeashPoints`) | Notes |
|---|---|---|
| `chain`, `thin`, `leather`, `retract` | `CollarPoint` (or `CrotchPoint` on crotch click, or `MinionSpotNow` on minions) | Standard cords; `retract` is forced for balloons (`Leashes.BalloonCord`). |
| `cuffs` | `WristPoint` (left and right wrists) | SFW (`LewdType` is false); target turns their back during `LeashReach`. |
| `nipple` | `NippleSpotNow` / `NipplePoint` | 18+ (`LewdType`); custom clamp placement via `SkinSpotPicker` (`Part.Clamps`). |
| `plug` | `PlugPoint` | 18+ (`LewdType`); skips `clip_click` sound on reach. |
| `cockring` | `ShaftRing` | 18+ (`LewdType`); attaches along erect/flaccid shaft or crotch fallback. |

**Flow:** Each look key (`"type/skin|rrggbb"`) pairs one of the eight types with a skin (`LookKeys.LeashSkins`) and an optional hex handle colour. Carrying a leash and Ctrl/Alt-clicking a character in `LeashMouse.UpdateLeashClick` starts `LeashReach.StartLeashReach`; on arrival, `LeashCommands.AttachLeash` adds a `LeashLine` and waits for `Consents` on synced pairs.

Ctrl-dragging or scrolling on a body, breast clamps, or minion runs `SkinSpotPicker` (caching spatial grids per `SkinCloud`/`CreatureCloud` via `ConditionalWeakTable`) while locking zoom in `UiOn` step `zoom lock`. `UiOn` steps `leash reach`, `leash window`, `rope grounds`, `leash actors`, and `balloons off` maintain clip state, stand-ins, and ground heights; `Tick` step `loose models` manages weapon-slot lending.

In `Bones`, `balloon` lifts ballooned actors early, `leash` and `leash: tied` run `LeashRopes` and `LeashArms`, and `stand-ins unheld` hides unused stand-ins. `PropModels` chooses between `LooseModels` and `StandIns`, while `StandInLooks` writes `.mtrl` files off-thread via `FilesAhead` and rebuilds Penumbra collections when `StandInsFrame` sees `PluginStarts.Penumbra()`.

**Lifetime:** Constructed in `Plugin.cs`. Steps in `Tick` (`loose models`), `UiOn` (`leash consent`, `balloons off`, `leash reach`, `leash window`, `rope grounds`, `leash actors`, `zoom lock`), and `Bones` (`balloon`, `leash`, `stand-ins unheld`, `leash: tied`, `loose models unposed`). `Unload.cs` runs `loose models`, `leash objects`, and `consents`.

**Failure modes and guards:** `LookKeys.LewdType` (`nipple`, `plug`, `cockring`) requires 18+ visibility and `Consents.LewdOk`. Non-balloon leashes reject `DrawnLalafell` targets, and Lalafell players can only leash minions unless using a balloon. `StandInLooks` bounds concurrent collections, rate-limits new looks per holder, and retries failed Penumbra creations rather than failing permanently.

**Test suites:** `Ropes`, `LegsDrawn`, `Camera`, `PropModels`, `OwnObjects`, `AdultOptions`, `Contracts`, `Gone`, `StopAll`.

## Carrying

Carrying lifts up to four characters onto a carrier using solved and mirrored pose tables, snapping hands to skin surfaces and dangling carried limbs cleanly.

| Class | File | Role |
|---|---|---|
| `Carrying`, `CarryFit`, `CarryPair` | `source/Carry.cs` | Manages carried slots, consent (`"cyk"`, `"cyn"`, `"cyc"`, `"cyd"`, `"cyb"`), GPose scene carries, fitted hand spots, and sync (`"cys"`, `"cyr"`). |
| `CarryData` | `source/CarryData.cs` | Stores all fifteen carry poses (mirrored shoulder/under-arm variants, `StandOn`, `HugHigh`, `OneArm`, and 18+ `UpsideDown`) plus `Straight`. |
| `CarryFrame` | `source/CarryFrame.cs` | `Bones` step `carry: pose` from end to end: `CarryPoser`, then the moved limbs, the head, and the hands that waited (`CarryHands`). |
| `CarryEdits`, `CarryLimbs`, `CarryHeads`, `CarryHands` | `source/CarryEdits.cs`, `source/CarryLimbs.cs`, `source/CarryHeads.cs`, `source/CarryHands.cs` | What each has made of their own hands and feet (`CarryLimbs` setting, `"cyl"`), put on the bodies by `MovedLimb`; the carried one's head turned to their target by the game's own motion; grabs and slaps of anybody in a carry, posed after it. |
| `CarrySwap`, `CarryWindow`, `BodyHandles` | `source/CarrySwap.cs`, `source/CarryWindow.cs`, `source/BodyHandles.cs` | Who carries whom turned round (`"cyw"`); the window, for either end of a carry; the handles on hands, feet, elbows and knees. |
| `CarryPoser` | `source/CarryPoser.cs` | Solves carrier/carried rigs (`Rig.Carry`), fits hands on skin, and dangles carried limbs. |

**Flow:** Requesting a carry publishes `"cys"` (target ident, pose kind, slot, optional `CarryFit` spots and nudge) and `"cyr"` (rotation overrides). Synced pairs prompt via `Consents.DrawCarryPrompt` and reply with `"cyk"`/`"cyn"` (plus `"cyc"`/`"cyd"` to separate carry from tail-drag consent, and `"cyb"` when refusing `UpsideDown`). `UiOn` step `carry` (`Carrying.UpdateCarry`) eases carries, orders nested carries (`OrderedCarries`) so a carried carrier poses first, and publishes `scene.Carries`.

In `Bones` step `carry: pose`, `CarryPoser` aligns bodies via APE `BodyReach.Align`, `Clearance.Separate`, and `ArmPlacer.ReachPalm`, using `CarryData.Straight` when carrying multiple people so one lean does not tip the carrier.

**Swapping:** either of the two asks with `"cyw"` (`[whom, count]`), and only an agreed carry can be swapped. Whoever is carried takes the other up (`Carrying.TakeUp`) and is agreed to at once (`CarrySwap.Step`), as that one clicked. Asked by whoever is carried, the carrier says yes first, as to any carry. The carried one is led facing the carrier's way (`LeadWalk.cs`), so they never walk backwards.

**Loose limbs:** what somebody has set to dangle (`Dangles`) is let go of by the carry and hangs, from how the carry has the rest of them: all of it in `Bones` step `dangle`. Whoever carries keeps their back and hips, and dragged along the floor no arms or legs hang (`Dangles.InCarry`).

**Lifetime:** Constructed in `Plugin.cs`. Steps in `UiOn` (`carry`) and `Bones` (`carry: pose`). Cleared on GPose leave (`ClearScene`), `TurnedOff`, logout, and the `carried weapons` and `let go` rows in `Unload.cs`.

**Failure modes and guards:** `CarryBodyOk` requires human torso/arm/leg bones. `UpsideDown` refuses Lalafell targets and requires `Consents.LewdOk`. Carried NPCs moved out of range are retargeted to their `Companions` copy via `CarryRetarget`.

**Test suites:** `Leaning`, `HandSet` (hands in a carry, moved hands), `Games` (`together`), `AdultOptions`, `Contracts`, `StopAll`, `Gone`.

## Dangling limbs, hanging hair, loose chains, and undressing

Secondary physics (`Dangles`, `HairFalls`, `LooseChains`) add gravity and motion to limbs, hair, tails, and ears, while `Undressing` and `PartialUndressing` remove clothing slots or Penumbra mod parts on request.

| Class | File | Role |
|---|---|---|
| `Dangles`, `DangleJoints`, `DangleWindow` | `source/Dangle.cs` | Simulates loose body parts (`Head`, `Torso`, `Hips`, `Arms`, `Hands`, `Fingers`, `Legs`, `Feet`, `Tail`, `Penis`) with knee hinges, joint limits, and sync (`"dg"`, `"dgs"`, `"dgy"`, `"dgl"`, `"dgr"`). |
| `HairFalls` | `source/HairFall.cs` | Reads `.phyb` hair physics off-thread (`Background.Run`) and swings hair locks under tipped heads. |
| `LooseChains` | `source/LooseChains.cs` | Wave-spring physics for ears, tails, and hair chains across partial skeletons; drops cached sets on `SkinDropped`. |
| `Undressing`, `UndressControls`, `UndressPiece` | `source/Undress.cs` | Maps touched body regions to five Glamourer slots (head, body, hands, legs, feet), handles pair consent, and restores on `/slappy redress`. |
| `PartialUndressing`, `PartialLookup` | `source/PartialUndress.cs` | Resolves touched mesh parts to Penumbra mod options via `Background.Run` and applies temporary settings. |

**Flow:** `Dangles.ApplyDangle` runs twice in `Bones`: `dangle: penis` runs before springs and hands so grabs take the shaft where it hangs, and `dangle` runs after kisses for all other parts (plus ragdoll limbs on `Balloons` and nearby NPCs/cutscene actors when `DangleNpcs` is on). `HairFalls.HairStart` captures the unposed head in `hair start` and `HairEnd` applies the gravity delta in `hair` after faces. `LooseChains` steps ear/tail/hair chains across partial skeletons.

Pressing the undress key (`UiOn` step `undress`) resolves the last placed hand's region. On self, `PartialUndressing` runs an async `PartialLookup` over Penumbra mod options to strip the touched sub-part, or falls back to `Undressing` setting an underwear `UndressPiece` or naked slot in Glamourer. On a synced pair, consent is requested and the pair's own client strips their character.

**Lifetime:** Constructed in `Plugin.cs`. `PermaDangle` keeps loose limbs across `STOP ALL`. `Unload.cs` clears pending lookups in the `undressing` row (`TurnedOff`) and reverts temporary Penumbra options in the `undressed parts` row (`Unloaded`).

**Failure modes and guards:** `Dangles` strips `LoosePenis` for Lalafell characters, active DPS givers, stroked shafts, and `LineUps`, and skips busy hands or carried bodies. `DangleJoints` clamps bone rotations against `JointLimits` so heads and knees never invert. `PartialUndressing` falls back to whole-slot Glamourer undressing if `PartialLookup` times out (`GaveUp`).

**Test suites:** `Skeleton`, `ModOptions`, `AdultOptions`, `Contracts`, `StopAll`, `Gone`.

## Hugging, pair emotes, and minions/pets

Hugging wraps both arms around a target's skin, pair emotes synchronize two-character hand and head animations across clocks, and minion helpers support kissing and leashing non-human pets.

| Class | File | Role |
|---|---|---|
| `Hugging` | `source/Hug.cs` | Requests target skin (`UseSkins`), picks two torso vertices, places two `HandHold.OnSkin` holds, syncs `"hgi"`. |
| `PairEmotes`, `DuoState`, `DuoPose`, `DuoGoal` | `source/PairEmotes.cs`, `source/PairEmoteMotion.cs` | Manages invitations, consent, local actor previews, and two-character hand/head posing (`"duo"`, `"duoSent"`). |
| `DuoRules` | `source/DuoRules.cs` | Pure clock sync (`LocalDuoStart`, `DuoElapsed`), crossed-invite tie-break (`YieldInvite`), RPS/Thumb War outcomes, `ReadDuo`/`ReceiveDuo`. |
| `BodyKind` | `source/Pet.cs` | `BodyKind.IsMinion` detection and `BodyKind.MinionTop` head-top kiss anchor for non-humanized companions. |

**Flow:** `/slappy hug` or the Hug tile (`UiOn` step `hug`) requests target skin and places two one-sided skin holds; pairs see the hands through hand sync and count stats from `"hgi"`. Minions detected by `BodyKind.IsMinion` use `BodyKind.MinionTop` for head-top kisses and `CreatureSkins` / `LeashMouse` (`source/LeashPets.cs`) for creature-surface leash clips.

For pair emotes (`UiOn` step `pair emotes`), `PairEmotes.UpdateDuo` sends a `DuoStage.Invite` over `"duo"`, breaking crossed invites deterministically via `DuoRules.YieldInvite`. Once the invitee replies `Joined` (after `EmotePolicy` or consent prompt, with a refusal cooldown in `duoRefused`), the host schedules `Playing` ahead and `DuoRules.LocalDuoStart` removes clock skew using `"duoSent"`.

In `Bones` step `signs`, `PairEmotes.BuildDuos` emits `SignChoice` entries with `DuoPose` (or mirrors solo signs for `DuoKind.Mirror`). `Signs` then poses the arms, and `Leaning.To` drives head contact for `Forehead` and `Kiss`.

**Lifetime:** Constructed in `Plugin.cs`. `Hugging` ends on re-invoke, target loss, or the `hug` row in `Unload.cs`; `PairEmotes.Stop` ends active invitations and previews.

**Failure modes and guards:** `DuoRules.ReceiveDuo` discards buffered `Invite` packets so cached snapshots never re-open consent prompts, and rejects out-of-window timestamps. Pair emotes abort if either player moves out of range, is busy with phone/fight/hands, or lacks a rig.

**Test suites:** `PairEmotes`, `Signs`, `SkinKeeper`, `Contracts`, `Gone`, `StopAll`.

## Signs and gestures

Signs pose one or both arms and finger joints into solo gestures, two-handed paired signs, face-contact gestures, phone signs, or pair emotes, with 3D edit handles and optional matching faces.

| Class | File | Role |
|---|---|---|
| `Signs`, `SignArm` | `source/HandSigns.cs`, `source/CharacterSigns.cs`, `source/SocialSigns.cs`, `source/SignFaces.cs` | Poses phone and character signs (`ApplySigns`, `PoseSign`), computes face contacts (`SocialContact`, `CloseSignGoal`), point aim, and sign faces (`SignFaceFor`, `MatchingLook`). |
| `SignSelection` | `source/CharacterSigns.cs` | Holds the active `SignChoice` (`Mine`) and phone sign (`PhoneSign`), plus dev/adult/Lalafell gates (`SignShown`, `SignAllowed`). |
| `SignTables` | `source/SignTables.cs`, `source/CharacterSigns.cs` | `Gesture` enum, `GestureNames`, `SignIcon`, `GestureShape`, `GestureTarget`, `SocialTarget`, `SignElbowPole`, `GestureLook`, `SignEditDefaults`. |
| `SignText` | `source/SignText.cs` | Serializes and validates `"hsg"`, `"hsgf"`, `"hspa"`, `"sg"`, `"hsga"`, `"hsgw"`. |
| `SignEdits`, `SignHandles` | `source/SignEdit.cs` | Stores per-sign hand/elbow edits (`Settings.SignEdits`), smooths remote edits (`RpEditSeen`), and draws 3D hand/elbow handles. |
| `SignExpression` | `source/SignFaces.cs` | Samples gaze, lids, smile, jaw, tongue, and cheek-hook pull for suggestive and cheek-hook signs. |
| `SignsWindow`, `SignsDevPage` | `source/CharacterSigns.cs`, `source/SignsDev.cs` | Main Signs UI (hand toggles, search, Keep Sign, Pair Emotes tab) and dev phone-sign/Blender JSON loader. |

**Flow:** Picking a gesture updates `SignSelection.Mine` (or `PhoneFaces.Sign` while the phone is out). `Signs.SignState` writes `"hsg"`, `"hsgf"`, `"hsga"`, `"hsgw"`, and `"hspa"` (when aiming at a target or ground spot via `Signs.DrawPointMode` in `source/SocialSigns.cs`). In `UiOn` step `sign handles`, `SignHandles.Draw` renders hand and elbow drag handles under `MouseOwner.Kind.Sign` and `Elbow`, supporting Ctrl-mirroring across both hands and saving into `Settings.SignEdits`.

In `Bones` step `signs`, `Signs.ApplySigns` steps `SignArm` curves, skips arms owned by holds, fight, phone, leading, carry, or balloons, and calls `PoseSign` (solving collarbone, shoulder, elbow, wrist, `PlacedHands`, and fingers). `Signs.SignFaceFor` and `Signs.MatchingLook` then feed `IdleWearers`.

**Lifetime:** Constructed in `Plugin.cs`. Steps in `UiOn` (`sign handles`) and `Bones` (`signs`). `PreserveSign` restores the chosen sign across reloads; otherwise `LowerSign` clears it on stop or turn-off.

**Failure modes and guards:** `Gesture` ID `13` is retired and skipped so older packets are never misread. Suggestive signs (`InAndOut`..`LipV`) require `AdultOptions.AdultShown` in lists and fail `SignAllowed` for Lalafell or non-human rigs. Paired signs wait until both arms are free so the two halves stay aligned. Remote signs beyond `HandsOffBeyond` continue stepping weights without posing bones.

**Test suites:** `Signs`, `HandleScreen`, `HandPlace`, `AdultOptions`, `Contracts`.

## Faces and expressions

The face pipeline drives reactive DPS expressions, idle expressions (including combined eye/mouth picks and favorites), sign/prop/tipsiness face overlays, held vanilla timelines, eye gaze, tongue/drool retargeting, and pose/recording exporters.

| Class | File | Role |
|---|---|---|
| `FaceReasons`, `FaceFacts` | `source/FaceFacts.cs` | Collects all per-frame face inputs (DPS roles, toy buzz, climaxes, voices, props, kissing, idle face, gaze) before `Faces.Step`. |
| `Faces`, `FaceMood`, `FaceWrite` | `source/Faces.cs` | Manages per-actor moods, queues impacts/drives/voices, composes faces (`Wear`), and records post-render head shift (`Record`). |
| `FaceWork`, `FaceMotion`, `FaceBones`, `FaceMath` | `source/FaceWork.cs`, `source/FaceDynamics.cs`, `source/FaceBones.cs`, `source/FaceMath.cs` | Ordered single-frame compositor, bone maps (including alternate Hrothgar jaw), and mouth fitting. |
| `GameLids` | `source/GameLids.cs` | Turns the lids after eyes that were turned, by running the game's own driver for that face on a copy of the pose. |
| `FacePoses`, `IdlePose`, `ExpressionStyles`, `MovingStyles`, `ExpressionPreviews`, `FaceDemo` | `source/FacePoses.cs`, `source/IdleFacePoses.cs`, `source/ExpressionStyles.cs`, `source/ExpressionPreviews.cs` | Static `FaceDelta[]` pose tables, reactive styles (`ExprStyle`), per-frame style animation, and dev style demo. |
| `IdleExpressions`, `IdleFaces`, `IdleWearers`, `WornFace`, `IdleFaceWindow` | `source/IdleExpressions.cs`, `source/IdleFaces.cs`, `source/IdleWearers.cs`, `source/WornFace.cs`, `source/IdleFace.cs` | Idle look catalogue (`IdleLook`), combine/priority rules (`ChosenWorn`), wearer lookup, preset switching, and Face window. |
| `FaceSaid` | `source/FaceSaid.cs` | Serializes and receives `"fm"`, `"fms"`, `"fmg"`, `"fmtg"`, `"fmtl"`, `"fmts"`, `"fmd"`, `"idf"`, `"idfe"`, `"idts"`, `"fmlp"`, `"fmtp"`. |
| `HeldFaces` | `source/Expressions.cs` | Plays vanilla `facial/pose/...` timelines directly on `FaceSlot = 2` for phone vanilla faces and kiss puckers (`"fx"`). |
| `FacePoseExport`, `FaceRecorder`, `FaceCapture`, `ExpressionCapture` | `source/FacePose.cs`, `source/FaceRecord.cs`, `source/FaceCapture.cs`, `source/ExpressionCapture.cs` | Exports `.pose` expression files (Brio/Anamnesis), records `face_record.jsonl`, captures `face_capture.jsonl`, and snapshots `expressions/<name>.json`. |

**Flow:** In `Bones`, `face record` (`FaceRecorder.Frame`), `expression capture` (`ExpressionCapture.Capture`), and `face capture` (`FaceCapture.Frame`) sample untouched game poses before `faces` (`FaceReasons.Apply`) runs. `FaceReasons` builds `FaceFacts` (checking `IdleWearers.ThroughEmotes`, `JustIdling`, and `IdleFaces.ChosenWorn`) and calls `Faces.Step`. For each actor, `FaceWork` runs in fixed layer order:

1. `Read` reads `pose->ModelPose`, undoing our prior write unless the game re-posed the bone and keeping Customize+ scales.
2. `GameFace` measures brow/cheek/lip deviation from rest so yielding idle faces fade under game emotes.
3. `TakeOff` blends the game expression toward rest. `FaceBones.KeepFaceBone` preserves gaze, the face roots and the physics rotations of every `j_ex_earring_` link on the face skeleton.
4. `Style` or `Steady` applies the `ExprStyle` (or combined upper + mouth idle styles) or arousal-blended steady face, followed by `Chew` for `Chew`/`Talk` looks.
5. `Reactions`, `Sign`, `Lids`, and `Response` layer impact/climax flashes, sign/prop overlays, the lids a drink, a joint or caffeine gives (`Tipsiness.FaceOf`), and audio-driven jaw/brow/lid responses (`FaceMotion.VoiceLevel`). `Lids` moves nothing but the lids and takes nothing off: talking, the game's expressions and a chosen idle face go on under it. Only passing out puts the face at rest.
6. `Glance`, `Tongue` (retargeting, tip lift/side turn, female Au Ra `AuRaMouthWiden`), `Blink`, `LidsAfterEyes` (the lids where the eyes look, by `GameLids`), and `Write` (including `DoubleTake` eye pop and selfie gaze lock) write `ModelPose`.

`WornFace` manages favorite switching and preserves the pre-phone expression via `KeepForPhone` and `PutBack`. `FacePoseExport.Keep` buffers local frames so the Face window's Export Pose slider can freeze and save a `.pose` file (`UiOn` step `face pose export`). In `Drawn` step `faces as drawn`, `Faces.Record` stores post-Customize+ `Drawn` poses and `DrawnShift` (used by `Drool`). Separately, `UiOn` step `held faces` runs `HeldFaces.Apply` on `TimelineSequencer` slot 2 for phone vanilla poses and kiss puckers, resetting pucker with a brief `Straight Face` pulse on release.

**Lifetime:** Constructed in `Plugin.cs`. Steps in `Bones` (`face record`, `expression capture`, `face capture`, `faces`), `Drawn` (`faces as drawn`), and `UiOn` (`held faces`, `face pose export`). `Unload.cs` runs `face record`, `face capture`, and `faces` (`HeldFaces.Release`), plus `Faces.TakeOff`.

**Failure modes and guards:** Lalafell characters are restricted to idle faces (`EverydayOnly` in picks; no DPS faces). `FaceBones.FaceBoneIndex` remaps alternate Hrothgar rigs (`j_jaw` -> `j_f_ago`, `j_*` -> `j_f_*`). `FaceWork.Read` checks both `Result` and `Drawn` so Customize+ bone scales never double-apply on static frames. `FacePoseExport.Take` omits Brio tags because LivePose rejects tagged `.pose` files.

**Test suites:** `FaceTables`, `Skeleton` (`Faces.cs`), `PropFaces`, `Contracts`, `StopAll`, `Gone`.

## Statuses, mode notes, and Honorific titles

Three UI edges surface character state: nameplate status lines synced between pairs, local on-screen/toast/DTR mode notes for Hand Lock and Mirror Hands, and automatic Honorific stat titles.

| Class | File | Role |
|---|---|---|
| `CharacterStatus`, `StatusWindow` | `source/CharacterStatus.cs` | Injects chosen status above nameplates via `NamePlates.OnNamePlateUpdate`, syncs `"stl"`, handles `/slappy status`. |
| `StatusLine` | `source/StatusLine.cs` | Ordered status table (`All`) and SeString line-break (`0x02 0x10 0x01 0x03`) prefix add/strip (`With`, `Without`, `Known`). |
| `StatusNotes`, `NoteStyle` | `source/StatusNotes.cs` | Draws movable on-screen pills, Dalamud notifications, and DTR server-info bar toggles for Hand Lock and Mirror Hands. |
| `HonorificTitle`, `HonorificPage`, `StatTitle`, `TitleTurns` | `source/HonorificTitle.cs`, `source/HonorificPage.cs`, `source/StatTitle.cs` | Formats stat counts (`{count}`), schedules rotating or rising titles, and pushes/clears them via Honorific IPC. |

**Flow:** `UiFirst` step `statuses` (`CharacterStatus.Tick`) runs even when disabled so it clears `Mine` on character switch and calls `NamePlates.RequestRedraw` only when the visible status hash changes. `CharacterStatus.Write` prepends the status line to the first occupied field among `Title` (prefix), `StatusPrefix`, or `Name`, stripping stale lines first.

`UiFirst` step `status notes` updates DTR clicks, toasts, and draggable overlays. `UiFirst` step `honorific title` (`HonorificTitle.UpdateHonorificTitle`) polls `TitleStats`, picks the next rotating (`TitleTurns.Always`) or newly risen (`TitleTurns.Risen`) stat, and calls `Honorific.SetCharacterTitle` (resetting on `PluginStarts.Honorific()` and area transitions).

**Lifetime:** Constructed in `Plugin.cs`. `CharacterStatus` is never saved; the `statuses` row in `Unload.cs` unsubscribes `OnNamePlateUpdate`, strips bytes from `AtkStage` `NamePlate` strings, and requests a redraw. The `honorific title` row clears Honorific only when `GetCharacterTitle` still matches our payload. `note notifications` and `note bars` clean up `StatusNotes`.

**Failure modes and guards:** Statuses carry zero consent authority. Adult statuses reject `LalaOnly` actors and require `ShowAdultStatuses` to view on pairs. `StatTitle.Made` rejects control characters and strings longer than Honorific's limit rather than truncating numbers. `HonorificTitle` backs off via `Retry` on IPC errors.

**Test suites:** `Statuses`, `AdultOptions`, `Counts`, `Contracts`, `StopAll`.

## GPose, own actors, line-ups, and test copy

Local staging spawns client-side actors (clones or MCDF looks), runs per-actor DPS/grab/carry/leash scenes in or out of GPose, aligns bodies with SimpleHeels before DPS, and provides a dev `TestCopy`.

| Class | File | Role |
|---|---|---|
| `Actors`, `ActorOne` | `source/Actors.cs` | Spawns client actors via `OwnObjects`, manages Actor Controls hand-swap, offsets (`LayActors`), and target lock. |
| `ActorStrip`, `ActorSpawnMenu` | `source/ActorStrip.cs`, `source/ActorSpawnMenu.cs` | The table of actors at the top of the DPS window (spawn, edit, target, presets, scene roles), and its "new actor" menu. It's always up in GPose (and for a Lalafell); else its people button, on `DpsPanel`'s give/receive row, puts it up in place of that row and the spots, and is on the table's title row to put it away. `DpsPanel` draws Toys, Align, STOP and the heart either way: with the table up, on its title row (`ActorStrip.Top`). A row DPS can't have (a Lalafell) shows only the actor. |
| `ActorRowControls` | `source/ActorRowControls.cs` | What's in the card that opens under a row for an actor of your own: Set Anim, Target you, Update Look, remove, offset and crouch, and (out of GPose) Actor Controls. |
| `SceneRoles` | `source/SceneRoles.cs` | Who gives and who receives in that table: what each had last (`SceneRoleByActor`, by `PresetKeys` identity), else guessed off their body (`PenisModes.HasPenisOnceRead`). A role picked by hand beats one had last, which beats a guess; only picks and roles a scene was made with are remembered. |
| `GuestActors` | `source/GuestActors.cs` | Another plugin's client-side characters (Plappy's partners), told over IPC. They count as actors of your own in `Scene`, for DPS with you or each other outside GPose, but are never spawned, dressed, moved or deleted here. |
| `ActorPreset`, `ActorPresets`, `ActorPresetsWindow`, `ActorNameCollections` | `source/ActorPreset.cs`, `source/ActorPresets.cs`, `source/ActorPresetsWindow.cs`, `source/ActorNameCollections.cs` | Looks saved by a player-shaped name (collection, design, profile, each optional), Plappy's and Instant Edit's read from their files; a preset's collection is assigned to its name in Penumbra, written down in the settings and taken back when its actor goes, at a zone change or logout, or at the next chance. |
| `ActorLooks`, `McdfReader`, `McdfLook` | `source/ActorLooks.cs` | Loads MCDF files or local snapshots via `Background.Run`, applies Penumbra/Glamourer/Customize+ in 3 stages, and recovers on plugin restarts. |
| `ActorAnimations`, `ActorPenumbra`, `ActorGlamourer`, `ActorCustomize` | `source/ActorAnimations.cs`, `source/ActorPlugins.cs` | Locks an actor into the player's timeline, listens to `GameObjectResourcePathResolved` to lend modded animation files across races, and wraps IPC. |
| `GposeSession`, `GposeWindow`, `GposeHandPoser`, `GposeStyles`, `PoseExport` | `source/GPose.cs`, `source/GposeScene.cs`, `source/GposeStance.cs` | Manages GPose entry/exit, puppet targeting (`gposePuppet`), hand/kiss/DPS/stance carry-over, per-actor style rebuilds, and `.pose` export. |
| `ActorSettings` | `source/GposeProfiles.cs` | Per-actor `Settings` clones (`gposeSettings`) and synthesized `RemotePlayer` styles (`gposeStyles`), plus GPose snapshot/restore of local DPS settings. |
| `GposeActors`, `GposeLinks` | `source/GposeActors.cs`, `source/GposeLinks.cs` | Unified scene inspection/editing and action list spanning `PosedDps`, `Carrying`, `Holds`, and `Leashes`. |
| `LineUps`, `LineUpBones` | `source/LineUp.cs`, `source/LineUpBones.cs` | Freezes animations at frame 0, aligns shaft-to-hole via `/heels temp set`, tracks user align nudges, and re-syncs DPS chains on start or redraw. |
| `TestCopy`, `TestCopyPage` | `source/TestClone.cs`, `source/TestCloneDev.cs` | Dev single client clone with standing/lying tilt (`Lay`), animation lock/freeze, and sparring toggle. |

**GPose action list (`GposeLinks`):**

| Action type | Owner | Editable properties on `GposeLink` |
|---|---|---|
| `0` (DPS), `1` (hand DPS), `6` (rimjob) | `PosedDps` | Giver/receiver/hole link. |
| `2` (carry) | `Carrying` | `Kind` (carry pose), `NudgeLeft`/`Up`/`Forward`, `Tip`/`Turn`/`Roll`. |
| `3` (hold hands) | `Holds`, `HoldPoses` | `Kind` (`SceneHoldNames`), queued via `Holds.GposeHandHold`. |
| `4` (leash), `5` (balloon) | `Leashes` | `Kind` (skin), `Length`, `Hand`, `ClipMoved`, `ChainScale`, `Clearance`. |

**Flow:** `Actors.SpawnActorClone` and `SpawnActorFromFile` allocate a client slot via `OwnObjects.Make` and copy the local player. For own looks, `ActorSpawn` copies the clone onto itself, calls `Companions.Unparent`, assigns a unique name from `ActorNames`, and forgets prior Glamourer state for that name.

`ActorLooks.Update` runs three stages: Stage 1 waits for the background MCDF read and creates/assigns a temporary Penumbra collection; Stage 2 applies Glamourer state and a temporary Customize+ profile (checking it did not land on the player); Stage 3 re-verifies the look without overriding a collection assigned later by another plugin.

Locking an actor into your animation (`ActorAnimations.Copy`) lends your loaded animation mods across `HumanCodes` race paths and listens on `Penumbra.GameObjectResourcePathResolved` (`OnPathResolved`, off-thread) to catch unmodded animation paths on demand.

On GPose entry, `GposeSession.GposeEnter` enables hand lock, ends `TailDrag`, snapshots local DPS settings (`ActorSettings.Enter`), and transfers live hands, kisses, stances (`GposeSession.StanceMovesRun`, called inside `Bones` step `crouch before hands`), and DPS pairs (`GposeSceneTake`) onto the `ObjectIndex >= 200` GPose copies.

Whose DPS settings are shown follows the GPose target, or a row picked in `ActorStrip`. Your GPose copy is you there, not an actor with settings of its own: picking it shows your own settings (`ActorSettings.EditedAs`), and it goes by them. An actor of yours keeps its settings while it is drawn anew; the one being edited is let go only after two seconds gone. `ActorSettings.Forget` drops them when the actor is removed.

While posing as another actor, `ActorSettings.GposeSelfMirror` mirrors your settings onto your GPose copy, and `GposeHandPoser.ApplyGposeHands` poses kept actor hands inside `Bones` step `hands` (refreshed in `UiOn` step `refresh hands`). Leaving GPose restores pre-GPose hands, kisses, settings, and own-actor scenes; what a preset picked or saved by hand for yourself holds stays as it is (`ActorSettings.Keep`). `PoseExport.Frame` (`Bones` step `gpose export`) writes `.pose` files off-thread via `FilesAhead`, and `LineUps.Begin` freezes both animations in `Bones` step `lineup: bodies` while solving `/heels temp set` in `UiOn` step `lineup`.

**Lifetime:** Constructed in `Plugin.cs`. Steps in `UiOn` (`gpose settings`, `gpose`, `actors kept`, `test copy kept`, `lineup`, `refresh hands`), `UiOff` (`gpose settings over`), and `Bones` (`actors`, `test copy`, `crouch before hands`, `lineup: bodies`, `waiting arms`, `hands`, `gpose export`). `Unload.cs` runs `actors`, `test copy`, `animation listener`, `line up`, `gpose hands` (`LoggedOut`), `gpose settings` (`LoggedOut`), and `gpose legs` (`LoggedOut`).

**Failure modes and guards:** `GposeTargetTick` refuses `StandIns` and dying `OwnObjects` so picking a stand-in never steals puppet state. `ActorSettings.ToSave` restores the pre-GPose snapshot before saving so GPose tweaks never overwrite normal settings. `ActorLooks.PenumbraStarted` and `OthersStarted` re-apply looks after Penumbra, Glamourer, or Customize+ reloads. `LineUps.Over` restores frozen animation speeds on unload.

**Test suites:** `Contracts` (`OwnActor`, `ActorsOwn`, `Copies`, `Gates`), `PluginStarts`, `OwnObjects`, `FirstUse`, `LineUps`, `Crouching`, `Gone`, `StopAll`.

## Sync keys owned here

`Plugin.MakeStateOut` and `Plugin.MakeStateIn` (`source/StateTable.cs`) wire these keys into pair snapshots (transport, rate limits, and consent framing live in [pairs.md](pairs.md)):

| Feature | Keys | Writer / Reader |
|---|---|---|
| Breast grabs | `"gt"` | `GrabTits.GrabTitsState` (emitted via `Climaxes`) / `GrabTits.ReceiveGrabTits` |
| Fights | `"fg"` | `Fight.FightState` / `Fight.ReceiveFight` (`source/Fight.cs`) |
| Holding hands & walking | `"l"`, `"lc"`, `"me"`, `"fwt"`, `"hsw"`, `"hswn"`, `"hnd"`, `"hnm"`, `"hps"`, `"hpa"`, `"hpp"` | `WalkSync`, `HandInHand`, `Leading.HoldNudgeState`, `HoldPoses`, `HoldMoves` (tail drag rides on `"td"` in `HandsSync` plus Carry consent) |
| Leashes, yanks & consent | `"ll"`, `"lm"`, `"lkb"`, `"lsc"`, `"lt"`, `"lo"`, `"lks"`, `"yk"`, `"ykt"`, `"lk"`, `"ln"`, `"lx"`, `"lhe"` | `LeashSync`, `LeashHands`, `Consents` |
| Carrying | `"cys"`, `"cyr"`, `"cyk"`, `"cyn"`, `"cyc"`, `"cyd"`, `"cyb"`, `"cyl"`, `"cyw"` | `Carrying.CarryState` / `Carrying.ReceiveCarry` (`source/Carry.cs`), `CarryEdits`, `CarrySwap` |
| Dangling limbs | `"dg"`, `"dgs"`, `"dgy"`, `"dgl"`, `"dgr"` | `Dangles` (`source/Dangle.cs`) |
| Hugging & pair emotes | `"hgi"`, `"duo"`, `"duoSent"` | `Hugging`, `PairEmotes`, `DuoRules` |
| Signs & edits | `"hsg"`, `"hsgf"`, `"hspa"`, `"sg"`, `"hsga"`, `"hsgw"` | `Signs`, `SignText`, `SignEdits` |
| Faces & held expressions | `"fm"`, `"fms"`, `"fmg"`, `"fmtg"`, `"fmtl"`, `"fmts"`, `"fmd"`, `"idf"`, `"idfe"`, `"idts"`, `"fmlp"`, `"fmtp"`, `"fx"` | `FaceSaid`, `HeldFaces` |
| Nameplate status | `"stl"` | `CharacterStatus` (`source/CharacterStatus.cs`) |

## Rules

- **Never reuse retired IDs or reorder wire-indexed lists**, because remote clients and saved presets transmit `SignTables.Gesture` (ID `13` is retired; comment in `source/CharacterSigns.cs`, held by `Signs` and `Contracts`), `StatusLine.All` (comment in `source/StatusLine.cs`, held by `Statuses` and `Contracts`), `ExprStyle.Id` (comment in `source/ExpressionStyles.cs`, held by `Contracts`), and `CarryData.Poses` (held by `Contracts`) by number.
- **Never apply an MCDF look or Customize+ profile to an un-renamed client copy**, because Penumbra, Glamourer, and Customize+ still identify it as the local player and overwrite the player's own look or profile (comments in `Actors.ActorSpawn` and `ActorLooks.Update`).
- **Never delete an actor's Penumbra collection or temp folder before `OwnObjects.OnceGone`**, because the game may still draw from those files until the object slot clears (`ActorLooks.TakeOff`, held by `OwnObjects` and `PluginStarts`).
- **Never reorder `dangle: penis` after `hands` or `dangle` before `hands`/`leash`/`carry: pose`**, because grabs must take the shaft where it hangs while loose limbs must yield to active holds, leashes, and carries (comment on `Dangles.ApplyDangle`, order held by `FrameSteps`).
- **Never accept buffered `duo` invite packets or treat `CharacterStatus` as consent**, because cached snapshots would re-open expired invitations (comment in `DuoRules.ReceiveDuo`, held by `PairEmotes`) and statuses change no permissions (doc comment on `CharacterStatus`).
- **Never expose adult features on Lalafell characters**, because grabs, non-balloon leashes, `UpsideDown` carry, suggestive signs, DPS faces, adult statuses, and adult Honorific titles enforce `LalaGuard`, `DrawnLalafell`, `LalaOnly`, or `SelfLalafell` locally and on received sync state (held by `AdultOptions`, `Statuses`, `Signs`).
- **Never apply the viewer's own settings onto a remote pair when a field was omitted**, because older clients expect omitted settings to stay off (doc comment on `ActorSettings.SentNone` in `source/GposeProfiles.cs`).
- **Never write Brio tags into `FacePoseExport` `.pose` files**, because LivePose rejects files containing tags (comment in `FacePoseExport.Take`).

## How to add ...

### A sign

1. Append a new enum value at the end of `SignTables.Gesture` in `source/CharacterSigns.cs` (before internal keyframes `Hook`..`ThumbPinned`, never reusing `13`), and add its matching display string to `SignTables.GestureNames` in `source/SignTables.cs`.
2. Add its icon in `SignTables.SignIcon`, finger pose in `SignTables.GestureShape` (plus optional `AccentShape`), wrist placement in `SignTables.SocialTarget` (or `GestureTarget`), and elbow pole in `SignTables.SignElbowPole` in `source/SignTables.cs`.
3. Update classification helpers in `source/SignTables.cs` (`PairedSign`, `AtFace`, `SuggestiveSign`, `DevOnlySign`, `GestureLook`) as needed. If it uses a custom face-contact landmark or dynamic face animation, add cases to `Signs.SocialContact` (`source/SocialSigns.cs`), `Signs.PoseSign` (`source/HandSigns.cs`), and `SignExpression.Sample` (`source/SignFaces.cs`).
4. Optionally record default hand offsets in `SignTables.SignEditDefaults` (`source/SignTables.cs`). If the sign is 18+, add it to `tests/AdultOptions`.
5. Run `tests\run.ps1 Structure,Signs,AdultOptions,Contracts`.

### A leash kind

1. Add the embedded `.mdl` (`LeashFiles/m8146b0001_<type>.mdl`) and register `(id, name)` in `LookKeys.LeashTypes` in `source/LookKeys.cs`. If it is 18+, add its id to `LookKeys.LewdType`.
2. Add any special anchor lookup in `LeashPoints.ClipSpot` and helper methods in `source/LeashPoints.cs`, and wire material/model path handling in `StandInLooks` (`source/StandInLooks.cs`) and `LookMaterials` (`source/LookMaterials.cs`) if it deviates from the standard leash `.mtrl`.
3. Update pose/rope/arm behaviour in `Leashes`, `LeashArms`, and `LeashRopes` (`source/Leash.cs`), clip-on facing or sound rules in `LeashReach` (`source/Leash.cs`), and UI selection in `LeashCommands` (`source/LeashWindow.cs`).
4. Update `LeashSync` (`source/LeashSync.cs`) only if new wire fields are needed (look keys already travel inside `"ll"` via `LookKeys.KnownSkin`), and update `Consents` (`source/LeashConsent.cs`) and `tests/AdultOptions` if adult-gated.
5. Run `tests\run.ps1 Structure,Ropes,PropModels,AdultOptions,Contracts`.

### A face

1. Capture or build the `FaceDelta[]` bone deltas (via `FaceCapture` / `ExpressionCapture`) and add the static pose data to `FacePoses` (`source/FacePoses.cs`) or `IdlePose` (`source/IdleFacePoses.cs`).
2. For an **idle expression**, pick an unused stable integer ID in the `200+` range (or `100+` for vanilla captures) and register it in `IdleExpressions.BuildIdleLooks` (`source/IdleExpressions.cs`) with `Add`, `Bake`, or `Mood`, choosing an `IdleGesture` and `IdleLipPose`. If it opens the mouth for a tongue by default, update `IdleFaces.TongueStyleOn` (`source/IdleFaces.cs`).
3. For a **reactive DPS style**, assign a new stable ID in `ExpressionPreviews.MakePreviews` (`source/ExpressionPreviews.cs`) with its base/accent poses and `FaceBeat`; `ExpressionStyles.ExprStyles` and `ReactiveStyle` pick it up automatically.
4. Run `tests\run.ps1 Structure,FaceTables,Skeleton,Contracts` (updating `tests/FaceTables/tables.txt` with `-- write` only when new static poses are intentional).

### A status

1. Append `(name, adult)` to the end of `StatusLine.All` in `source/StatusLine.cs`; never insert or reorder earlier entries because pairs transmit the array index in `"stl"`.
2. `CharacterStatus` and `StatusWindow` (`source/CharacterStatus.cs`) automatically list it under SFW or `18+`, enforce `LalaOnly` if `adult` is true, match `/slappy status <name>`, and sync `"stl"`.
3. Update `tests/Statuses` (and `tests/AdultOptions` if adult).
4. Run `tests\run.ps1 Structure,Statuses,AdultOptions,Contracts`.

### Something an actor of your own can have

1. Add the per-actor state field to `ActorOne` in `source/Actors.cs` (or, if it is a DPS/body setting shared with GPose actors, add the field to `Settings`, include it in `ActorSettings.GposeOnlyFields` in `source/GposeProfiles.cs` if GPose-only, and wire its state writer/reader in `GposeStyles.RebuildStyle` in `source/GPose.cs`).
2. Add control methods on `Actors` (`source/Actors.cs`), apply per-frame behaviour in `Actors.UpdateActors` (`UiOn` step `actors kept`) or `Actors.LayActors` (`Bones` step `actors`), and clean it up in `Actors.LetActorGo` (and `ClearOffset` if leading overrides it).
3. Expose the control in `ActorRowControls` (`source/ActorRowControls.cs`) under `DrawButtons` or `DrawFields` (and in `GposeActors` / `GposeLinks` if GPose IPC or the GPose action list should read or edit it).
4. If it calls Penumbra, Glamourer, or Customize+, route the call through `ActorPenumbra`, `ActorGlamourer`, or `ActorCustomize` (`source/ActorPlugins.cs`) and re-apply on `PluginStarts` in `ActorLooks` or `Actors.UpdateActors`.
5. Run `tests\run.ps1 Structure,Contracts,PluginStarts,OwnObjects,Gone,StopAll`.
