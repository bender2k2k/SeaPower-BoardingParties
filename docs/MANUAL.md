# Boarding Parties 2.1.0 for Sea Power

Source code: https://github.com/bender2k2k/SeaPower-BoardingParties

Boarding and capturing ships, in two ways:

- **Galleys and sailing ships** throw grappling hooks, haul the enemy alongside and send their men over the rail.
- **Modern ships and helicopters** send a boarding team: by boat with a ladder, or down a rope. The ships never touch.

## Files
- `BoardingParties.dll` - the plugin (loaded by Anchor Chain)
- `ammunition/`, `systems/weapons/boarding_weapons.ini`, `language_en/` - the hooks as a weapon, and its names
- `people/` - the figures (nato, wp, pir, uk, fr, hop): one mesh per posture, one texture per uniform
- `vessels/bp_rib.ini`, `ships/bp_rib/` - the boat of the modern teams, a unit of the game
- `missions/Boarding Parties/` - two test missions: modern boarding, pirates

## Modern boarding (2.0)

### The order
1. Select a helicopter in the air, or a warship. **Boarding team** is in her weapons list, with the number of men.
2. Click it, then right-click the ship to board (Esc to cancel).
3. To call the team back before anybody is aboard: click the entry again ("Recall boarding team") or cease fire. A new course or a return to base also calls it off.

### Who can send a team
- **Helicopters** with at least 8 free seats (`TransportCapacity` of the aircraft or of its loadout): up to 16 men. A helicopter that has landed its team takes a new one when it lands on its base.
- **Warships** of 120 t or more, with a hull at 40 % or better: 4 to 16 men by boat, depending on her size. Not carriers, not submarines, not merchant ships.
- **Small fighting craft** from 3 to 120 t (Boghammar, P-4, P-6, Zhuk, Libelle, Komar...): 4 to 8 men, whom they carry over and above their crew. They have no boat: they go alongside themselves.
- **Pirates**: any ship, dhows and fishing boats too, that the mission declares (see below).
  A ship's file can give another number: `[BoardingParty] Marines=20`, `Name=Marines`.

### By helicopter
She flies out at 200 ft, comes over the clearest part of the deck, matches the ship's speed and hovers. One man goes down the rope every 4 s (every 15 s by winch when the masts keep her above 27 m). Then she is free again. Limits: target at 25 kn or less, sea state 6 or less.

### By boat
The ship closes to one mile, lowers the boat and keeps about 450 m off the beam. If you give her another course the boat goes on alone. One man climbs every 10 s. **The boat is a unit like any other** (2.1): it is on the map, sensors see it, and guns that are free to fire open up on it, those of the target, of her escorts or of an aircraft. If it is sunk, the men still in it are lost; those already aboard go on. It goes back to the ship by itself. Limits: target at 15 kn or less, sea state 4 or less, and a side no higher than 8 m (25 ft): a higher ship can only be boarded by helicopter.

### Small craft alongside
From 700 m she runs in, lies alongside at the speed of the target and the men climb from her own deck; then she draws off and is free again, without her team. Limits: target at 15 kn or less, sea state 3 or less, a side no higher than 8 m. She is under fire like any other unit, and if she is lost the men still in her go with her. Another order while she runs in calls the boarding off. One craft at a time boards a ship; the others can cover her.

### What the crew does
Merchant crews are not soldiers. Each ship decides once:

| Attitude | Chance | What happens |
|---|---|---|
| Compliant | 70 % | stops, no resistance: yours in 2 to 5 minutes |
| Obstructs | 25 % | holds her course at full speed, crew locked in the engine room: 10 to 23 minutes |
| Resists | 5 % | part of the crew fights with what it has |

A warship of her own side within 5 miles makes her hold out more often; damage makes her give in.

**A warship is another matter.** Her whole crew is against the team, a few armed at first and more every minute. From the bench, 16 men against:

| Target | Taken |
|---|---|
| Missile boat, 28 people | nearly always, if she lets herself be caught |
| Corvette, 90 people | 1 in 8 |
| Frigate, 215 people | never |

The helicopter also has to reach her through her own anti-aircraft fire, and an open boat in front of a warship ready to fire does not live long. A ship already wrecked, with few people left, can be taken.

### After the capture
She changes side, hoists the flag of the nation that took her, stops and holds fire. The team stays aboard as a prize crew and defends her if the enemy tries to take her back.

### Taken back, and taken again
A ship can change hands any number of times. Whoever comes to a prize fights the prize crew aboard, and she does not stop for him.

- **Freed.** When her own side takes her back, she hoists her own flag again and her crew works her. A neutral ship freed by the player goes back to being neutral. The team returns to the ship it came from (a helicopter takes a new one on its base).
- **Kept.** A ship that you were the first to seize, or that belongs to the enemy, stays yours. The AI keeps what it takes, except ships of its own side.
- **Two sides at once.** If others are already going aboard, or fighting there, a team can still be sent, also to a ship of your own: it waits close by and goes in when the matter is decided. If the crew has thrown the boarders out, it is not needed.

Bench, men against 8 pirates who hold a ship: 12 always win, 8 five times in six, 5 about one time in four.

### Crews
People aboard, in this order: `[Sail] Complement`, `[BoardingParty] Crew`, `[General] Crew`, otherwise by type and displacement (merchant ships 5 to 30, frigate about 210, large carrier about 4,900). Fewer when the ship is damaged.

### For mission makers: `[CampaignVariables]`
```ini
[CampaignVariables]
BoardingAI=True                      ; the AI may board the player's merchant ships (off by default)
Boarding_NeutralVessel3=Obstructs    ; attitude of that ship: Compliant, Obstructs or Resists
Boarding_Taskforce2Vessel1=Pirates   ; this ship carries pirates: 8 men, or "Pirates 5" for another number (4 to 16)
Captured_NeutralVessel3=False        ; True while others hold her, False again when she is freed
Captures_NeutralVessel3=0            ; how many times she has changed hands
Holder_NeutralVessel3=Neutral        ; the side that holds her now: Taskforce1, Taskforce2, Neutral
```
The last three are for trigger conditions (`VariableCheck`); write only those you need.

**Where the prizes go.** Left to themselves, the ships the AI takes stay where they are taken. Two ways to send them somewhere:

1. *A haven*, one line. Two minutes after the capture the prize gets under way for it, and stops when she is within a mile:
```ini
Boarding_Haven=40 -12                ; miles east and north of the centre of the map, with a space and no comma; or a unit: Boarding_Haven=Taskforce2Vessel1
Haven_NeutralVessel3=55 3            ; optional: a haven for that ship alone
InHaven_NeutralVessel3=False         ; becomes True when she arrives: the time to take her back has run out
```
2. *A trigger of the game*, for anything else: the ship can be given orders whoever holds her.
```ini
[Mission]
NumberOfTriggers=1

[Trigger1]
Name=The prize sails
Condition_Condition1_Type=VariableCheck
Condition_Condition1_Variable=Captured_NeutralVessel3
Condition_Condition1_CheckType=IsTrue
ConditionsCompleted=<Condition1>
Action_Units=NeutralVessel3
Action_UnitWaypoints=40,0,-12
Action_UnitTelegraph=4
```
A trigger fires once; for a ship that may be taken more than once add `Repeatable=True` and a second condition, or use the haven, which starts again at every capture.

**Pirates** need no `BoardingAI`. On the enemy side they board any merchant ship they have detected within 12 miles, neutral or yours, that makes 15 kn or less and has no warship of yours within 4 miles; up to three boardings at once. A dhow or a trawler sends a skiff from 4 miles, a small craft goes alongside herself. They fight less well than a trained team (0.6 to 1), and a ship they hold flies no flag. On the player's side the order is in the weapons list. If you board a pirate ship, the pirates still aboard defend her.

With `BoardingAI` on, the enemy sends one team at a time, from a helicopter within 20 miles or a warship within 6, against merchant ships of yours that it has detected and that have no warship of yours within 4 miles.

## Grappling hooks: galleys
- A unit declares its party: `[BoardingParty] Marines=10, Name=Hoplites` (optional `Crew=N`). Rounds shown = men aboard; men = min(men, initial x integrity) as the ship is damaged.
- The trireme of *Classical Trireme* boards with the hooks like the sailing ships; there is no menu any more. Order the hooks within 0.15 nm (280 m).
- **To ram and board:** order the ram first, then the hooks on the same ship. The men go over when the hulls meet. If the ram misses, she closes for the hooks.
- Hulls that already touch are made fast at the first throw.
- The boarder's oars are in on both sides from the approach until her hull is clear again (needs the Galleys plugin 1.1.3 of *Classical Trireme*). Small sailing vessels take their sweeps in when the hooks bite.
- Grappled ships are held together (2.5 m gap). The boarder is eased clear, swung parallel and drawn in: 5 to 25 s, depending on the angle. Above 12 kn the target tears free; apart for 15 s the boarders return.
- Defenders: the target's party if declared; else her crew if she is a warship; merchant crews do not fight.
- Fight: one exchange every 4 s; the attacker wins it with probability A / (A + D x SailorWeight).
- Capture at zero defenders. Survivors split: half (rounded up) stay as prize crew, the rest return.
- Cease fire (X) brings the survivors back. The AI orders the hooks when the defence weighs at most 0.7 x its men.

## Sailing ships (1.1): grappling hooks and real crews
The age-of-sail ships of *Hearts of Oak* board with **grappling hooks**. These rules apply to ships that carry
`BP_Grapples` and sail with *Sailing*.

### Ordering the boarding
- **The weapon.** `grappling_hooks` ("Grapples" in the weapons list), weapon system `BP_Grapples`.
- **The order** is given at up to 0.15 nm (280 m) and stays valid. The ship comes alongside by herself; *Broadside*
  stands aside while she does.
- **The throws.** Every `ThrowSeconds` (6 s), when there is at most `GrappleReachMeters` (45 m) of water between the
  hulls, the hooks are thrown:
  - they bite with 95 % probability at 10 m and with 60 % at 45 m;
  - the two ships' speeds may differ by 4 kn at most;
  - every throw is reported, and the order in progress shows the range.

### Who fights
**The boarders.** They are real men, counted by *Sailing*:

- `BoardShare` (40 %) of her men fit for duty go across;
- they leave the ship (`Detach`) and come back (`Rejoin`).

| Crew quality | Green | Seasoned | Veterans | Ultra |
|---|---|---|---|---|
| Weight per man | 0.8 | 1.1 | 1.2 | 1.35 |

**The weights of the two sides:**

- **Boarders** = men × quality × `AssaultBonus` (1.3).
- **Defenders** = men fit for duty × `DefendShare` (0.6) × quality × morale.
- **Morale** = 0.3 + 0.7 × ((men fit + boarders away) / complement)² × √(hull integrity), between 0.3 and 1.

### The fight (1.2)
One exchange every 4 s. The fight is at the rail: what counts is the men who meet the boarders there, not the
whole crew.

- **At the rail** stand `DefendShare` (60 %) of her men fit for duty, weighted by quality and morale. The rest are at
  the guns, aloft and below.
- **The rush.** At the first clash the boarders weigh `Shock` (1.6) times as much; against a ship already battered by
  gunfire a further × (1 + `Surprise` (0.5) × (1 − her morale)). The advantage fades over `ShockExchanges` (3
  exchanges, about 12 s).
- **The mood of the day.** Each fight draws the resolve of both sides (`MoodDefenders` 0.3, `MoodBoarders` 0.2): some
  crews give way at once, some fight to the last man.
- **Losses.** Each exchange `LossRate` (2.5 %) of the men of both sides fall, shared by the dice.
- **Who breaks.** Each exchange the defenders may give way, with probability up to `BreakDefenders` (0.15), and the
  boarders may lose heart, up to `BreakBoarders` (0.3): the more the odds and the losses are against a side, the
  likelier it breaks (`BreakWidth` 0.15 sets how sharply).
  - **The defenders break:** the ship strikes.
  - **The boarders break:** they go back over the rail; four in five return aboard, the rest are cut off and taken.
    Their own ship is carried only if the defenders left outweigh the men she kept aboard `CounterRatio` (2) times,
    and then one time in two (`CounterChance`).

**What to expect** (Monte Carlo, the frigate boarding with 40 % of her men):

| Case | Carried |
|---|---|
| A frigate against a frigate untouched by gunfire | about 1 in 3 (her own ship practically never lost) |
| The same frigate after a good pounding | about 4 in 5 |
| *Speedy* against *El Gamo*, with 50 men against 300 | about 1 in 12 |
| *Shannon* against *Chesapeake* | about 6 in 7 |

**Rules of the fight:**

- A ship being boarded cannot board another, and a ship that is boarding cannot be boarded (1.2.2): the first hooks to bite win, the other ship's order is called off.
- When a ship strikes, her boarders aboard another ship lay down their arms.

### After the fight
- **Prize crew.** At least `MinPrizeCrewShare` (15 %) of the prize's complement is put aboard. She then sails with
  them.
- **Colours.** She hoists the captor's colours.
- **The AI** orders the grapples only when its boarders weigh at least as much as the enemy's defence, and only within
  `AiGrappleGapMeters` (90 m). Before that, its tactics bring it close.
- **On screen** (`Animate`): boarders and defenders fight in pairs where her own crew figures stand, and there is musketry from the tops.

## Configuration
`BepInEx\config\com.silvio.seapower.boarding.cfg`: GrappleRangeMeters 25, BoardGapMeters 5, MaxGrappleKnots 12, SecondsPerExchange 4, PrizeCrewShare 0.5, SailorWeight 1, ApproachTimeoutMinutes 30, BreakAwaySeconds 15, MaxHeldTurnDegPerSecond 6.
Modern boarding (2.0): HelicopterTeam 16, TeamWeight 3, HelicopterMaxTargetKnots 25, HelicopterMaxSeaState 6, BoatMaxTargetKnots 15, BoatMaxSeaState 4, BoatMaxFreeboardMeters 8, SmallCraftMaxSeaState 3.
Sailing ships: BoardShare 0.4, DefendShare 0.6, AssaultBonus 1.3, GrappleReachMeters 45, AiGrappleGapMeters 90, ThrowSeconds 6, MinPrizeCrewShare 0.15, Animate true.
Boarding fight (1.2): Shock 1.6, ShockExchanges 3, Surprise 0.5, BreakDefenders 0.15, BreakBoarders 0.3, BreakWidth 0.15, MoodDefenders 0.3, MoodBoarders 0.2, LossRate 0.025, CounterRatio 2, CounterChance 0.5. CriticalChance and CriticalFromExchange are no longer used.

## Diagnostics
`BepInEx\BoardingParties\BoardingParties.log`.

## For modders: a sailing ship that boards
Add the grappling hooks to the unit ini. The mod ships the `grappling_hooks` ammunition.

```ini
[WeaponSystemN]  #grappling hooks
Type=Missile
SystemName=BP_Grapples
Mount=Dummy
NumberOfContainers=1
Container1=Dummy
Container1_Position=0,0.1,0
Container1_Rotation=0,0,0
FiringArcs=-180,180
AssociatedMagazine=MagazineGrapples
PreloadAmmunition=True

[MagazineGrapples]
NumberOfAmmunitionTypes=1
Ammunition1=grappling_hooks
Ammunition1_Count=330
ModuleType=SmallMagazine
```

- **The crew** comes from the ship's `[Sail] Complement`.
- **The captor's colours** use the flag submodel `Flag1`.

## Version history
- 2.1.0:
  - The boat is a real unit: it can be seen, selected, fired at and sunk.
  - New figures: modern teams (Western or Soviet uniform by nation) on the rope, on the ladder, in the boat and on deck; sailors of 1800 and hoplites, boarders and defenders, who fight in pairs and fall.
  - A boarding ladder on the ship's side.
  - Small fighting craft (3 to 120 t) board with their own hull.
  - Pirates, declared by the mission; the AI can take its prizes to a haven.
  - A ship taken back returns to her own side and flag; the mission can follow who holds her.
- 2.0.0: modern boarding.
  - Helicopters with 8 seats or more and modern warships send boarding teams; no ini file of theirs has to be changed.
  - Merchant crews comply, barricade themselves or resist; warships fight back.
  - Every ship has a crew, by type and displacement.
  - The AI may board your merchant ships, only in missions that ask for it.
  - The trireme uses the grappling hooks; the boarding menus are gone.
- 1.3.0: ships no longer spin round each other.
  - Ships made fast together do not collide with each other (needs Ramming & Collisions 1.1.5 if you use that mod).
  - The boarder is hauled to the side where she lies when the hooks bite, never through the other hull.
  - Two ships closing to board each other: the one ordered later holds on and lets the other come.
  - One boarder on each stretch of the side; the others wait.
  - A fight ends if the ship boarded becomes friendly (e.g. taken by another of your ships).
  - A grappled ship that keeps spinning breaks loose.
- 1.2.2: one boarding at a time - a ship being boarded cannot board, a ship boarding cannot be boarded (no more ships grappling each other).
- 1.2.1: the log and the mod list show the right version.
- 1.2.0:
  - the fight is at the rail; the rush of the boarders and the mood of the day;
  - morale decides who breaks instead of critical results;
  - repulsed boarders return, and their ship is carried only by a much stronger defence.
- 1.1.2:
  - no critical result before the third exchange;
  - a prize hoists her captor's colours.
- 1.1.1:
  - an AI ship no longer re-orders the hooks every second;
  - the AI grapples only within 90 m of water.
- 1.1.0:
  - sailing ships: grappling hooks, real crews from Sailing, weights and morale, prize crews;
  - boarders and musketry on screen.
- 1.0.3: the plugin's log is no longer flooded by the AI's repeated boarding offers.
- 1.0.2: the boarding order is now taken as soon as it is given (on Sea Power 0.9.3 it could wait for ever on the launcher's reload and never start). ships already within reach of the grappling hooks (just rammed, entangled, side by side) are boarded at once, with no approach and no new ram. BoardApi for other mods (IsBoarding, TargetOf, PhaseOf).
- 1.0.1: the plugin now starts from the Workshop copy through Anchor Chain (in 1.0.0 it did not start).
- 1.0.0: first release.
