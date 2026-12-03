# RUSTLIKE: Tuning Guide

Where to change how the game plays and feels, mechanic by mechanic.

## The fast way: the Game Tuning window

**Tools → RustLike → Game Tuning** opens one window with every tunable script, grouped by the
sections below. It shows each component's normal Inspector, so:

- Changes go straight to the real prefab / asset / scene object (Undo works).
- **Prefab and asset values** can be edited any time; press **Save Assets** (or Ctrl+S).
- **Scene values** (marked *scene* below) need that scene open; the window has an **Open scene** button.
- Hover any field for its tooltip; every value below has one.

You can also edit everything the normal way: select the prefab/asset in the Project window, or the
object in the scene, and use the Inspector. Paths below are under `Assets/RustLike-Project/`.

> Values marked with a default are what the game currently ships with.

---

## 1. Player movement

`Prefabs/Player.prefab` → **First Person Controller**

| Value | Default | What it does |
|---|---|---|
| Walk Speed / Sprint Speed | 10 / 15 | Ground speed (Shift = sprint) |
| Jump Height | 2 | Units the player can jump |
| Max Slope Angle | 50 | Steepest walkable slope (degrees) |
| Ground Stick | 2 | How hard the player is held to slopes/hill tops |
| Look Sensitivity / Max Pitch | 2 / 85 | Mouse look |
| Strafe Tilt Angle | 2.5 | Camera roll when strafing |
| Sprint Fov Boost | 15 | Extra FOV while sprinting forward |
| Aim Fov Multiplier / Aim Sensitivity Multiplier | 0.7 / 0.6 | Right-click aim zoom and slower look |

Gravity strength on the planet: `Prefabs/XP2-010.prefab` → **Gravity Attractor → Gravity**.

## 2. Health, regen and damage feedback

`Prefabs/Player.prefab` → **Player Stats**

| Value | Default | What it does |
|---|---|---|
| Max Health | 100 | |
| Regen Per Second / Regen Delay | 3 / 4 s | Slow regen after not being hit for Regen Delay |
| Out Of Combat Delay / Out Of Combat Regen Per Second | 5 s / 15 | Fast regen after no hits *and* no shots |
| Damage Vignette, Vignette Duration, Fade Sharpness | VignettePNG, 1 s, 2.5 | Red screen flash on hit |
| Damage Sound, Volume, Pitch Range | DamageSound, 0.8, 0.85–1.15 | Hit sound |
| Game Over Scene | DeathScene | Loaded when health hits 0 |

## 3. Gun and energy (ammo)

`Prefabs/Player.prefab` → **Player Shooting**

| Value | Default | What it does |
|---|---|---|
| Damage | 25 | Per hit (before Damage powerup) |
| Fire Rate | 0.12 s | Time between shots (hold LMB = full auto) |
| Shoot Range | 100 | Hitscan distance |
| Energy Max / Energy Cost | 30 / 1 | Shots per full charge |
| Charge Delay / Charge Rate | 1.5 s / 8 per s | Recharge starts after Charge Delay |
| Shoot Sound, Volume, Pitch Range | ShootSound | |
| Impact Sparks | on | Small spark/flash where shots land |
| Aim Hand Offset / Aim Speed | | Where the hand moves when aiming |

Tracer look: `Assets/Resources/Tracer.prefab` → **Bullet Tracer** (lifetime, widths, colors, muzzle flash size).

## 4. Hands and footsteps

`Prefabs/Player.prefab`
- **First Person Hands**: run-only-when-sprinting; debug G/F keys (off; powerups own those keys).
- **First Person Hand** (one per hand): insert offsets, USB meshes.
- **Player Footsteps**: Clips (empty = generated placeholder steps), walk/sprint step distance, volumes, pitch range.

## 5. HUD

`Prefabs/Player_Hud_V2.prefab`

- **Canvas Scaler → Reference Resolution** (1440 × 810): overall HUD size. Smaller numbers = bigger HUD.
- **Health HUD** / **Energy HUD**: position, segment height, segment count (Energy), colors, empty-bar
  color (Inactive Orange), **Low Fraction** (0.25) / **Low Color** / **Low Pulse Speed** (red warning),
  **Boot Sound** (robot_start_up, Health only) and **Recharge Sound** (health_recharge / bullet_recharge).
- **Timer HUD** / **Score HUD**: position, width, font size.
- **Crosshair HUD**: dot size and color.

## 6. Powerups

**Pickup and hotbar**: `Prefabs/Player.prefab` → **Powerup Inventory**

| Value | Default | What it does |
|---|---|---|
| Grab Key / Use Key | G / F | Slots are always 1–0 |
| Grab Range | 3 | How close you must be to grab |
| Max Equipped | 3 | Powerups active at once (matches the 3 arm USBs) |
| Select / Grab / Use Sound | Nav / Select / power_up_used | |

**Effects**: `Prefabs/Player.prefab` → **Powerup Effects** (every effect in one place)

| Powerup | Values (default) |
|---|---|
| Health | Health Refill Seconds (0.6) |
| Ammo | Ammo Refill Seconds (0.6) |
| Speed | Speed Multiplier (1.6), Speed Distance (150) |
| Jump Boost | Jump Multiplier (2.5), Jump Count (5), Jump Boost Sound |
| Damage | Damage Multiplier (2), Damage Duration (15 s) |
| Mega Laser | Laser Radius (1.5), Range (200), Width (1.2), Fade, Color, Sound, Shake Strength (1) / Seconds (0.45) |

**Spawning on Planet 1**: *scene* `Planet-1-RobotWorld` → **PowerupSpawner** object

| Value | Default | What it does |
|---|---|---|
| Powerups list → Rarity | Health/Speed/Jump Common, Ammo Uncommon, Damage Rare, Mega Laser Super Rare | Tier per type |
| Common / Uncommon / Rare / Super Rare Weight | 10 / 5 / 2 / 1.2 | Chance = weight ÷ total of all entries |
| Max Powerups / Refill Below / Refill Amount | 30 / 15 / 10 | |
| Max Slope, Clear Radius/Height, Max Above Ground | 35°, 0.8/2.5, 4 | Where spots are allowed |

**Looks**: `Prefabs/Powerups/Powerup_*.prefab` → **Powerup Aesthetic** (float height/speed, spin speed, glow
size/intensity). Bubble colors are the materials in `Materials/Powerups/`.

## 7. Enemies

`Models/Gun-Robot-Enemy.prefab` → **Gun Enemy Stats**; `Models/Sword-Robot-Enemy.prefab` → **Sword Enemy Stats**

| Value | Gun | Sword | What it does |
|---|---|---|---|
| Max Health | 40 | 150 | Score per kill is 10 (in EnemyStats code) |
| Wander / Chase Speed | 4.5 / 6.5 | 2 / 3.5 | |
| Detect / Lose Range | 100 / 101 | 100 / 101 | When they notice / give up on you |
| Stop Distance, Turn Speed | 1.5, 360 | 1.5, 360 | |
| Example Damage | 5 | 50 | Damage per shot / swing |
| Sight Range, Fire Interval, Aim Timeout | 18, 1 s, 2.5 s | n/a | Gun only |
| Attack Range, Swing Timeout | n/a | 10, 2 s | Sword only |

Animation feel (walk bob, servo, idle twitch, hit reaction, death, sparks): **Enemy Procedural Animator** on
the same prefabs. Hit flash color/duration: **Enemy Hit Flash** (added in code; defaults in `EnemyHitFlash.cs`).

## 8. Waves (Planet 1)

*scene* `Planet-1-RobotWorld` → **WaveManager** object

| Value | Default | What it does |
|---|---|---|
| Starting Enemies / Enemies Added Per Wave | 30 / 3 | Wave size = start + (wave − 1) × added |
| Time Between Waves / Spawn Interval | 5 s / 0.5 s | |
| Spawn Min / Max Distance | 40 / 90 | Ring around the player (along the surface) |
| Keep Out Of View, Viewport Margin | on, 0.1 | Spawns only where the camera can't see |
| Relocate Threshold / Min / Max Distance | 150 / 25 / 50 | Far-away enemies get moved closer (out of view) |

## 9. Planet, sky and atmosphere (Planet 1)

- `Prefabs/XP2-010.prefab`: **Gravity Attractor** (gravity), **Planet Collider Setup** (use *Bake Colliders Now*
  before building), **Planet Mod** (Bandy's effects: aurora, beacons, city lights, debris, haze, meteors, smoke,
  storms; each has an Enabled toggle).
- *scene* `Planet-1-RobotWorld`:
  - **StarLight → Day Night Cycle**: Day Length Seconds (300), Time Scale, Orbit Axis, night speed, star color/
    intensity, glow, bloom.
  - **BEACON → Beacon Pulse**: pulse speed, color, pillar brightness, light range (45) and intensity.
  - **Planet Overhaul**: surface tone, sky, fog/ambient, sun, dust/storms, lightning, fissures, ambient audio.
  - **Return To Ship**: rocket boarding / take-off cinematic.

## 10. Dungeon

| Where | Values |
|---|---|
| `DungeonData/DungeonSettings.asset` | Room Count (20), Room Spacing (15 × 15), Use Random Seed / Seed |
| `DungeonData/EnemyProfiles/*.asset` | Which enemy prefabs spawn per room type, and their weights |
| `DungeonData/RoomDefinitions/*.asset` | Room prefab, type, weight, min/max depth |
| *scene* `Dungeon` → **Dungeon Generator** | Door handling, generate on start, player spawning |
| `Prefabs/DungeonParts/Rooms/BossRoom.prefab` → **Dungeon Exit** | Return scene, detect height, Kill Depth (15), message |
| `Prefabs/DungeonTeleporter.prefab` → **Transition** | Scene it loads |

## 11. Hub and ship

*scene* `Hub`
- **Planetary Injection Transition** (on the Starship): Max/Starting Fuel (100), Launch Fuel Cost (10),
  Trip Base/Distance Cost (5 / 40), Fuel Recharge Per Second (0.25), Travel Speed (60), Min/Max Travel
  Seconds (4 / 10), orbit speed, chase camera.
- **Screen1Script**: monitor interact distance, aim assist, zoom sharpness, **Exit Max Seconds** (0.6).
- **Land Launch Script**: interact key/distance for landing.
- **Planet Orbit** (one per planet): name, can land, orbit around the sun, ship parking.
- **Hub No Combat**: keep crosshair on/off.

## 12. Menus, death screen and audio

| Where | Values |
|---|---|
| `Assets/Resources/Global_Audio_Manager.prefab` → **Audio Manager** | Music clip per state, Scene Music table |
| `Prefabs/PauseMenu.prefab` → **Pause Menu** | Pause key, panel size/offset, logo, Title Ghosts, hologram flicker/scanlines/glitches, sounds |
| *scene* `Main Menu` → **SettingsMenu** | Settings layout/colors, TV-on sound |
| *scene* `Main Menu` → Canvas → **Main Menu Continue** | Label, click sound |
| *scene* `DeathScene` → Canvas → **Death Sequence** | Fade delays/durations, hold time, death sound, music fade |

Player volume (Master / Music / SFX) is set in-game from the Settings menu and saved per machine.
