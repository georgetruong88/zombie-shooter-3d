# Dead Zone — 3D Zombie Shooter (Unity 6.3 LTS)

First-person wave-survival zombie shooter set in a foggy parking lot at night. The scene is assembled from C# at runtime.
It uses real assets (all free, see [CREDITS.md](CREDITS.md)):

- **Zombie variety:** walkers are 70% turned civilians: men and women (businessman, construction workers, casual, dresses), with teen variants (smaller, quicker, higher voices) and elderly variants (stooped, slow, ashen, deeper voices). A procedural posture (hunch, lolling head, reaching arms) turns their human walk cycles into a shamble. Some runners are sprinting teens. Press B on the title screen for the bestiary.
- **Zombies:** rigged, animated models (walk, run, attack, headbutt, flinch, two deaths, boss scream), driven by a Playables cross-fader. Walk and run speed is matched to movement so feet don't slide. The headshot hitbox follows the animated head bone.
- **Guns:** first-person gloved arms with idle, shoot and reload animations, holding a Glock, Mossberg 590A1 and AKM. Spent brass and shotgun shells eject with physics and tinkle when they land.
- **Recorded sound:** real 1911, Benelli Nova and AK-47 shots, layered close-mic plus distant echo. Also reloads, dry-fire, flesh and bone impacts, surface ricochets, zombie moans/attacks/deaths, monster roars, concrete footsteps, pain cries, panic breathing at low HP, and a cricket and crow night ambience. A city reverb zone covers the arena, and distant zombies are muffled by a low-pass filter.
- **World:** PBR asphalt and concrete (Poly Haven), wrecked cars, a police car with strobing lights, containers, dumpsters, trash, tyres, chain-link barriers, burning barrels and sodium street lamps.
- **Third person (default):** an over-the-shoulder camera that pulls in against walls. The animated survivor's legs follow your movement (walk, jog, run, backpedal, strafe), the upper body always aims at the crosshair, and two-bone IK keeps both hands on the gun. Muzzle flash, tracers, casings and the flashlight come from the held gun. **V** switches to first person, where your shadow still shows.
- **Music:** an adaptive CC0 soundtrack that cross-fades between six tracks: title, calm wave, horde-is-close, the Butcher, between waves, and game over.
- **Zombie navigation:** zombies follow a NavMesh baked at runtime, so they path around cover instead of getting stuck in corners.
- **Rendering:** deferred lighting, soft shadows, a weapon-mounted flashlight (F), bullet-hole and blood decals, and post-processing (ACES grade, bloom, ambient occlusion, vignette, grain).

## Asset Store zombies (optional, recommended)

The most realistic zombie bodies come from 7 free Unity Asset Store packs. The packs aren't committed here, because the Asset Store EULA doesn't allow redistributing them. To install them:
1. Add the packs to your Unity account. They're listed in [CREDITS.md](CREDITS.md).
2. Open the project. Go to **Window → Package Manager → My Assets**, and click **Download** on each pack.
3. Import them, with either:
   - the menu **Zombie Shooter → Import Asset Store Zombies**, or
   - this command:
     ```bash
     for p in ~/.local/share/unity3d/Asset\ Store-5.x/*/*/*.unitypackage; do Unity -batchmode -quit -projectPath . -importPackage "$p"; done
     Unity -batchmode -quit -projectPath . -executeMethod ZombieShooter.EditorTools.AssetStoreSetup.Configure
     ```
   Either way, the import converts the City People URP materials to Standard and builds `Resources/ZombieRoster.asset`, which lists 17 Humanoid bodies and the shared zombie clips.

Without the packs, the game falls back to the glTF zombies.

## Run it

1. Open **Unity Hub** (`~/Applications/Unity Hub.AppImage`), sign in, and activate a free **Personal** license
   (Preferences → Licenses → Add).
2. Hub → Installs → **Locate** → `~/Unity/Hub/Editor/6000.3.27f1/Editor/Unity` (already downloaded).
3. Hub → Projects → **Add** → `~/Projects/zombie-shooter-3d`, then open it.
4. On first load, `ProjectSetup` creates `Assets/Scenes/Main.unity` and opens it. Press **Play**.
   (Any scene works. `Bootstrap` spawns the GameManager if a scene has none.)

Build a standalone player from the menu **Zombie Shooter → Build Linux / Build Windows**, or from the CLI:

```bash
~/Unity/Hub/Editor/6000.3.27f1/Editor/Unity -batchmode -quit -projectPath . \
  -executeMethod ZombieShooter.EditorTools.BuildScript.BuildLinux -logFile build.log
./Builds/Linux/DeadZone.x86_64
```

## Maps

Six maps. Clear 5 waves on a map (the Butcher comes on wave 5) to unlock the next; your score carries over. On the title screen, **◀ ▶** picks any unlocked map. Progress is saved.

| # | Map | Character |
|---|---|---|
| 1 | Parking Lot | The original: night fog, wrecks, a police cruiser, burning barrels |
| 2 | Downtown | A 110 m street between lit building fronts, with container and cruiser blockades. Zombies come from both ends and from doorways. Runner-heavy |
| 3 | Gas Station | Tight cover around pump islands under a flickering canopy, with a lit store. Crawler-heavy, fewer pickups |
| 4 | Hospital Yard | Dense cold fog, failing lamps, ambulances strobing blue. Doctors, women, the elderly and children |
| 5 | Construction Site | Dawn: a low orange sun, warm haze, stacked containers, scaffolding, crates. Workers and brutes |
| 6 | Rooftop | The final stand: a parapet above a night skyline, zombies pouring from four stairwells, a 1.4× Butcher. Clearing it shows the victory screen |

Difficulty climbs across maps: zombie toughness and gun unlocks follow `map × 2 + wave`, and horde size `6 + 3 × wave + 2 × map`. Each map bakes its own NavMesh.

## Headless smoke test

`tools/smoke.sh [seconds] [WxH]` runs the Linux build in a private Xvfb display with a bot. The bot aims at the nearest zombie's head, fires, and switches guns. The script logs a status line every 2 s and saves screenshots to `Builds/smoke/`.
Use `SMOKE_ARGS=-passive tools/smoke.sh 60` to check zombie pathing and melee: the bot never fires, and god mode keeps HP at 1 or above.

Last verified on 2026-11-02 in Xvfb with llvmpipe at 640×360, running 55–90 FPS with 0 exceptions:
- **Active run, 120 s:** reached wave 4 with 33 kills and the shotgun unlocked at wave 3.
- **Passive run, 60 s:** all 8 wave-1 zombies walked about 39 m through cover to the player and hit for melee damage.

Use `-animcheck` to measure each body's walk cycle (feet height, hip bob, hip drift, torso roll, the clip's own ground speed) and log it.

Player flags: `-level N`, `-startwave N`, `-weakzombies` (tests: 10% zombie health), `-smoketest`, `-smoketime N`, `-god`, `-lowgfx` (forward rendering, no shadows/AO), `-passive`, `-gunshowcase` (cycles view models for screenshots).

On the real Iris Xe GPU at full quality, a 45 s bot run at 1280×720 held 58–60 FPS (2026-11-03).

## Controls

| Key | Action |
|---|---|
| WASD / arrows | move |
| Shift | sprint (stamina) |
| Space | jump |
| Mouse | aim, LMB fire (hold for rifle) |
| R | reload |
| F | flashlight |
| V | third / first person |
| M | music on/off |
| B (title screen) | bestiary: see every zombie type, including the boss |
| 1 / 2 / 3, wheel | switch weapon |
| Esc / P | pause (−/+ change mouse sensitivity, Q quit) |

## Gameplay

- **Waves.** Wave *n* has `5 + 3n` zombies, and they rise out of the ground along the perimeter. After you clear a wave you get a score bonus, ammo and +15 HP, then 8 s until the next one.
- **Zombies**
  - **Walker:** 6 skin/clothing tints and 2 walk styles.
  - **Runner** (wave 2+): fast, lunges to bite.
  - **Crawler** (wave 3+): drags itself low and fast, bites ankles, hard to hit.
  - **Brute** (wave 4+): bloated and tanky, always drops loot.
  - **The Butcher** (every 5th wave): a 2.4× crimson giant with glowing red eyes and a red aura. He rises in front of you while the lamps stutter, gets a named health bar and an off-screen pointer, his steps shake the ground, and he enrages at half health.
  - Every attack is telegraphed by an attack animation. Back off before the strike lands and it misses.
- **Weapons**
  - **Pistol**: infinite reserve ammo.
  - **Shotgun**: unlocks at wave 3. 9 pellets, damage falls off with range.
  - **Rifle**: unlocks at wave 5. Full-auto, spread grows while you keep firing.
  - All guns are hitscan, and **headshots deal ×2 damage**. A killing headshot pops the head off.
- **Pickups.** Zombies sometimes drop health kits (+35) or ammo boxes. Drops lean toward whatever you're short on.
- **Score.** 100, 150, 300 or 1000 points per kill depending on zombie type. Headshots add +50 %. Your high score is saved in PlayerPrefs.

## Code map (`Assets/Scripts`)

| File | What it does |
|---|---|
| `GameManager.cs` | state machine (title/playing/intermission/paused/game over), waves, spawning, scoring, restart, `Bootstrap` |
| `PlayerController.cs` | FPS movement, look, stamina, head-bob, shake, recoil, health |
| `WeaponSystem.cs` | weapon defs, fire/reload/switch, raycasts, tracers, muzzle flash, procedural view-model |
| `Zombie.cs` | primitive-built zombie, rise-from-ground, steering + avoidance + separation, slam attack, hit flash, death |
| `Arena.cs` | night parking lot: fog, moonlight, walls, cars, crates, barriers, street lights, burning barrels, spawn ring |
| `Pickup.cs` | health / ammo drops |
| `Hud.cs` | OnGUI HUD and menus |
| `Sfx.cs` | recorded clip library (by category) + synthesized wind, horn and casing tinks; 3D one-shots |
| `Models.cs` | loads, scales and centres the glTF models; `ModelAnimator` Playables cross-fader |
| `Decals.cs` | bullet holes, blood splatter and pools (pooled cutout quads) |
| `PostFX.cs` | post-processing profile (grade, bloom, AO, vignette, grain) |
| `tools/build_sfx.py` | builds `Resources/Audio` from the downloaded recordings |
| `Art.cs` | material cache, primitive helpers, debris particles, flicker light |
| `Editor/ProjectSetup.cs` | creates the main scene and the `Resources` template materials (these keep Standard/Sprites shaders in builds), registers the scene, makes sure the legacy Input Manager is enabled |
| `Editor/BuildScript.cs` | menu/CLI builds |
| `SmokeTest.cs` | `-smoketest` bot for headless gameplay checks |

Uses the Built-in Render Pipeline, legacy `UnityEngine.Input`, glTFast (model import) and Post Processing v2.
If the console says *"You are trying to read Input using the UnityEngine.Input class…"*, set
Project Settings → Player → **Active Input Handling = Both** and restart. `ProjectSetup` tries to do this automatically.
