# Boarding Parties 1.3.0 for Sea Power

Marines who board and capture ships.

## Files
- `BoardingParties.dll` - the plugin (loaded by Anchor Chain)
- `ammunition/boarding_party.ini`, `systems/weapons/boarding_weapons.ini` (`BP_Boarding`), `language_en/` - the weapon and its names

## Rules
- A unit declares its party: `[BoardingParty] Marines=10, Name=Hoplites` (optional `Crew=N`). Rounds shown = men aboard; men = min(men, initial x integrity) as the ship is damaged.
- Fire the `boarding_party` ammunition at a ship. Salvo menu: **Ram** (default; calls Ramming & Collisions' RamApi by reflection, then grapples if the hulls are close) or **Alongside** (approach on the beam, match speed, grapple at <= 25 m and < 3 kn difference).
- Grappled ships are held together (2.5 m gap). The boarder is eased clear, swung parallel and drawn in: 5 to 25 s, depending on the angle. Above 12 kn the target tears free; apart for 15 s the boarders return.
- Defenders: the target's party if declared; else warships 5 x sqrt(displacement t) (damage-reduced), civilians 0.
- Fight: one exchange every 4 s; the attacker wins it with probability A / (A + D x SailorWeight).
- Capture at zero defenders: `TransferToTaskforce` to the boarder's side (weapons on hold, stopped). Survivors split: half (rounded up) stay as prize crew, the rest return.
- Collision avoidance is suspended for the boarder and the grappled target.
- Cease fire (X) or "Recall boarders" brings the survivors back. The AI fires it when the defence weighs at most 0.7 x its men.
- Right-click menu on your ships with a party: "Board alongside...", "Board by ramming..." (with Ramming & Collisions), "Cancel boarding" / "Recall boarders".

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
- **On screen** (`Animate`): 4 to 30 figures in the boarders' colours on the enemy's deck, and musketry from the tops.

## Configuration
`BepInEx\config\com.silvio.seapower.boarding.cfg`: GrappleRangeMeters 25, BoardGapMeters 5, MaxGrappleKnots 12, SecondsPerExchange 4, PrizeCrewShare 0.5, CrewPerSqrtTon 5, SailorWeight 1, ApproachTimeoutMinutes 30, BreakAwaySeconds 15, MaxHeldTurnDegPerSecond 6.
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
