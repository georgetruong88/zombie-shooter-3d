# Dead Zone — 3D Zombie Shooter (Unity 6.3 LTS)

First-person wave-survival zombie shooter. The whole game is built from C# at runtime: arena, zombies, guns, procedural sound, HUD.
There are no imported models, textures or audio files, and no hand-authored prefabs.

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

## Headless smoke test

`tools/smoke.sh [seconds] [WxH]` runs the Linux build in a private Xvfb display with a bot. The bot aims at the nearest zombie's head, fires, and switches guns. The script logs a status line every 2 s and saves screenshots to `Builds/smoke/`.
Use `SMOKE_ARGS=-passive tools/smoke.sh 60` to check zombie pathing and melee: the bot never fires, and god mode keeps HP at 1 or above.

Last verified on 2026-11-02 in Xvfb with llvmpipe at 640×360, running 55–90 FPS with 0 exceptions:
- **Active run, 120 s:** reached wave 4 with 33 kills and the shotgun unlocked at wave 3.
- **Passive run, 60 s:** all 8 wave-1 zombies walked about 39 m through cover to the player and hit for melee damage.

Player flags: `-smoketest`, `-smoketime N`, `-god`, `-lowgfx` (no shadows, 2 pixel lights), `-passive`.

## Controls

| Key | Action |
|---|---|
| WASD / arrows | move |
| Shift | sprint (stamina) |
| Space | jump |
| Mouse | aim, LMB fire (hold for rifle) |
| R | reload |
| 1 / 2 / 3, wheel | switch weapon |
| Esc / P | pause (−/+ change mouse sensitivity, Q quit) |

## Gameplay

- **Waves.** Wave *n* has `5 + 3n` zombies, and they rise out of the ground along the perimeter. After you clear a wave you get a score bonus, ammo and +15 HP, then 8 s until the next one.
- **Zombies**
  - **Walker**: the basic zombie.
  - **Runner** (wave 2+): fast and fragile.
  - **Brute** (wave 3+): big and tanky, always drops loot.
  - **Boss** (every 5th wave).
  - Every attack is telegraphed by an overhead wind-up and a slam. If you back off before the slam lands, you take no damage.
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
| `Sfx.cs` | all sound effects synthesised at startup (gunshots, groans, wind, etc.) |
| `Art.cs` | material cache, primitive helpers, debris particles, flicker light |
| `Editor/ProjectSetup.cs` | creates the main scene and the `Resources` template materials (these keep Standard/Sprites shaders in builds), registers the scene, makes sure the legacy Input Manager is enabled |
| `Editor/BuildScript.cs` | menu/CLI builds |
| `SmokeTest.cs` | `-smoketest` bot for headless gameplay checks |

Uses the Built-in Render Pipeline and legacy `UnityEngine.Input`, with no package dependencies beyond the built-in modules.
If the console says *"You are trying to read Input using the UnityEngine.Input class…"*, set
Project Settings → Player → **Active Input Handling = Both** and restart. `ProjectSetup` tries to do this automatically.
