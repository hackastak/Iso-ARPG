# Phase 3: combat

Real-time melee combat on the iso ground plane: a player swing, a first enemy (the placeholder "Bandit"), hit feedback
and a tiny HUD. As in phases 1 and 2, the rules live in engine-free C# (`src/Core/Combat`, unit-tested) and the Godot
nodes are thin adapters.

## Controls

| Input | Action |
| ----- | ------ |
| WASD / arrows | Move |
| Space | Attack toward the mouse cursor (the facing if the mouse isn't in use; `attack` action). Left click now moves / attacks / uses: see [controls.md](controls.md) |
| R | Restart after death (`restart` action) |
| N | Toggle the nav overlay. While it is on, **left-click sets the path-probe point and does not click-move or attack**. Space still attacks |
| Mouse wheel | Zoom |

`attack` and `restart` are in `project.godot`. `InputSetup.EnsureDefaults()` also adds them at runtime if they're
missing, so an editor that saved an older `project.godot` can't break the controls.

## Architecture

```
src/Core/Combat/          engine-free, System.Numerics only, tested in tests/Game.Core.Tests
  HitData                 what one hit carries: damage, direction, knockback force, hit-stop, shake, source faction
  Faction, CombatRules    who may hit whom (same faction never hits)
  DamageCalc              raw * multiplier - flat reduction, clamped; whole number for damage text
  HealthState             current/max, invulnerability window, heal, reset
  Cooldown                countdown
  AttackTimeline          startup -> active -> recovery; JustEnteredActive fires once per swing
  Knockback               separate decaying velocity, iso-aware (vertical squashed), resistance 0..1
  Trauma                  screen-shake trauma 0..1, linear decay, shake = trauma^2
  HitStopTracker          overlapping freezes use the longest one, capped; ticks on real time
  Steering                ground distance, separation push, direction helpers
  EnemyBrain              Idle / Chase / Attack / Hurt / Dead state machine (owns its AttackTimeline + Cooldown)
  GroundShapes            ground-plane ellipses and swing arcs

src/Data/                 Godot Resources ([GlobalClass], so they appear in "New Resource")
  AttackData              damage, knockback, startup/active/recovery/cooldown, reach, radius, arc, slowdown, hit-stop, shake
  EnemyData               id, name, Stats (StatsData: health, damage bonus, armour, move speed), Speed, knockback resistance,
                          flinch, aggro/leash/attack range, AttackData, loot, sprite, colour

src/Nodes/Combat/         reusable components
  Health (Node)           wraps HealthState. Signals: Damaged(amount, current, max), HealthChanged(current, max), Died
  Hurtbox (Area2D)        layer hurtbox. ReceiveHit() -> DamageCalc -> Health, flashes FlashTarget, raises the HitReceived C# event, tells CombatFx
  Hitbox (Area2D)         layer hitbox, mask hurtbox. While Active, hits each hostile overlapping Hurtbox once per BeginSwing()
  CombatFx (Node2D)       one per level: damage numbers, hit-stop (Engine.TimeScale), forwards trauma to CameraRig
  DamageNumber            floating text, rises and fades
  SwingArc                placeholder swing/telegraph drawn with _Draw
src/Nodes/Player.cs       movement + attack + knockback + death
src/Nodes/Enemies/Enemy.cs  EnemyBrain adapter: NavigationAgent2D chase, separation, attack, flinch, death fade
src/Nodes/UI/Hud.cs       health bar, "You died / press R"
src/Nodes/CameraRig.cs    + AddTrauma() screen shake
```

### Flow of one hit

1. The attacker's `AttackTimeline` enters Active, so the owner calls `Hitbox.BeginSwing(attack.ToHit(...))` and sets
   `Hitbox.Active = true`.
2. Each physics tick, `Hitbox` checks `GetOverlappingAreas()`. A `Hurtbox` that's enabled, hostile (`CombatRules.CanHit`)
   and not yet hit this swing gets `ReceiveHit(hit with direction = attacker feet -> target feet)`.
3. `Hurtbox` computes the final damage, calls `Health.TakeDamage`, flashes its `FlashTarget`, raises `HitReceived` (the
   owner applies knockback and, for enemies, a flinch) and calls `CombatFx.OnHit` (damage number, shake, hit-stop).
   A killing hit gets 1.5x the shake and freeze.
4. `Health` emits `Damaged` / `HealthChanged` / `Died`, which the HUD, enemy health bar and death handling listen to.

### Hit-stop safety

`CombatFx` sets `Engine.TimeScale` to `HitStopTimeScale` (0.05) when a freeze starts and back to 1 when
`HitStopTracker` says it ended. The tracker runs on real time (`Time.GetTicksUsec`), so the freeze can't stall itself.
Overlapping hits extend to the longest request instead of stacking, capped at `MaxHitStop`. The scale is also reset to
1 in `CombatFx._ExitTree`, in `CombatFx._Ready` (a fresh level always starts unfrozen) and before an R restart.

### Enemy behaviour (EnemyBrain)

- **Idle → Chase** when the player is alive, within `AggroRange` ground pixels, and in line of sight
  (`MapData.SegmentBlocked`, so walls and pillars block vision), or when hit.
- **Chase**: a `NavigationAgent2D` follows the baked nav region from LevelBuilder. Its target is refreshed every
  `PathUpdateInterval` (0.2 s, staggered per enemy). Queries wait until the nav map has synced once. Movement uses the
  same iso convention as the player (vertical speed halved). A separation push keeps enemies from stacking, and
  enemies also collide with each other.
  - **With line of sight** the enemy heads for the player (closing the last bit directly) and may start attacks.
  - **Without line of sight** (player ducked behind a wall) it keeps following the nav path to the **last place it saw
    the player**, stops and searches there, and never attacks through a wall. Regaining sight resets the countdown.
  - It **gives up** (back to Idle) when the player is beyond `LeashRange`, or has been out of sight for
    `LoseSightTime` seconds (`EnemyData`, default 4 s; 0 = gives up the moment sight is lost).
  - Starting a chase still needs line of sight (unchanged), or being hit.
  - **Corner sticking**: path waypoints are accepted from 10 px (`PathDesiredDistance`) so corners are cut, not
    scraped. If an enemy tries to move but achieves under 30% of its speed for 0.25 s (`StuckDetector`), it refreshes
    its path and steers along the wall it touched (`Steering.WallSlide`, with a small push away) for `UnstickTime`
    (0.3 s), alternating sides on repeats.
- **Attack** when within `AttackRange` and the cooldown is ready: it faces the player and holds still. During startup
  the body heats up and a red outline arc is the telegraph. The active window shows a solid arc and the hitbox is live,
  then recovery. Cooldown runs from the attack's start.
- **Hurt**: a non-lethal hit interrupts the attack and flinches for `HurtStun` (0 = never flinch). Getting hit always
  aggroes the enemy (within leash), even out of sight.
- **Dead**: collision off, the hitbox and hurtbox stop, it fades out over `DeathFadeTime`, then it is freed. If the enemy's `EnemyData.Loot` is set, `LootDropper` then rolls that table and scatters pickups (see phase4-stats-items-loot.md).

## Tuning

Most of the feel is data. Edit the `.tres` files in the Inspector (double-click them in the FileSystem dock):

| File | What to try |
| ---- | ----------- |
| `resources/attacks/player_basic.tres` | `Damage` 12, `KnockbackForce` 280, `Startup` 0.08 / `Active` 0.10 / `Recovery` 0.18, `Cooldown` 0.40, `Reach` 24, `HitboxRadius` 22, `MoveSpeedMultiplier` 0.35, `HitStop` 0.06, `ShakeTrauma` 0.3 |
| `resources/attacks/bandit_slash.tres` | the Bandit's swing. `Startup` 0.4 is the dodge window |
| `resources/enemies/bandit.tres` | `Stats` = `resources/stats/bandit_stats.tres` (`MaxHealth` 40, `Damage` 0, `Armor` 0, `MoveSpeed` 1; the same `StatsData` the player uses, see loot.md), `Speed` 95 (base px/s), `AggroRange` 220, `LeashRange` 380, `LoseSightTime` 4, `AttackRange` 34, `KnockbackResistance` 0.2, `HurtStun` 0.2, `BodyColor` |

Node exports (select the node in the scene):

- `Player` (Player.tscn): `Speed` 220 (base move speed; the MoveSpeed stat from gear multiplies it), `AttackBufferTime`, `KnockbackResistance`, `KnockbackDeceleration`. `BaseStats` is `resources/stats/player_base.tres` and supplies max health (100). `Health` child: `InvulnerabilityTime` 0.5.
- `Enemy` (Enemy.tscn): `PathUpdateInterval`, `ArriveDistance`, `UnstickTime`, `SeparationRadius`, `SeparationStrength`, `KnockbackDeceleration`, `DeathFadeTime`, `ShowHealthBar`.
- `CombatFx` (TestLevel): hit-stop on/off, `HitStopTimeScale`, `MaxHitStop`; shake on/off, `PlayerHitShakeMultiplier`; damage-number colours, rise, lifetime, size.
- `CameraRig` (TestLevel): `ShakeMaxOffset` 9 px, `TraumaDecay` 1.6/s, `ShakeFrequency` 30.
- `Hurtbox`: `Radius`, `Armor` (damage taken × 100 / (100 + armor); the player and enemies set this from their Armor stat), `FlashColor`, `FlashTime`. The old `FlatReduction` export is gone (it was always 0).

Ranges are in **ground pixels**: the vertical screen difference counts double, so 64 means the same in every direction.

The Inspector-vs-code rule from phase 1 still applies. Values saved in a `.tscn`/`.tres` override the C# defaults.

## Adding an enemy type

1. FileSystem > New Resource > `StatsData` (health, damage bonus, armour, move-speed multiplier) in `resources/stats/`,
   then `EnemyData` with `Stats` set to it, a base `Speed`, and an `AttackData` for its attack.
2. Either set it as `Data` on an instance of `Enemy.tscn`, or set `EnemyOverride` on the level's `LevelBuilder` to use
   it for every `e` spawn. (Per-letter enemy types in the map legend are a later step.)

## Map spawns

`e` in `data/maps/*.txt` is an enemy spawn on a floor cell (walkable, included in the nav mesh). LevelBuilder instances
`EnemyScene` there as a direct child of the y-sorted level, so enemies sort against walls, pillars and the player. Maps
without `e` still load. Launch with `-- --no-enemies` to skip spawning. The `--probe` self-test never spawns enemies.

## Static checks

`python3 tools/check_scenes.py` (repo root) validates the scenes and resources without the engine. It checks that
ext_resource files exist, that resource ids are declared, that NodePaths resolve, and that every property set on a C#
node or resource is a real `[Export]` (catches typos and renames).

## Known placeholders and limits

- The player (knight) and the Bandit (skeleton) use Gridwright eight-direction sprites (see art-gridwright.md). The swing and the
  Bandit's telegraph are still a `_Draw` arc (`SwingArc`). `EnemyData.BodyColor` only colours the old polygon body
  (`Visual/Body`), which `Enemy.tscn` no longer has.
- Attacks aim at the mouse cursor once the mouse is used (falling back to the facing direction), and left-click moves / attacks (GD-19, see controls.md). The swing arc and hitbox use the exact direction; the sprite snaps to 8 facings.
- Player damage, armor and move speed also come from equipped items (phase 4). Enemies use the same `StatsData` stats
  through `EnemyData.Stats` since the loot pass (see loot.md).
- No enemy avoidance (RVO). Separation and body collision are enough for a handful of enemies.
- Sound and music were added later (GD-17, GD-19; see audio.md): swing, hit, hurt and death cues, footsteps and combat music.
