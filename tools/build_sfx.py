#!/usr/bin/env python3
"""
Build the game's sound set from downloaded CC0 / CC-BY recordings (see CREDITS.md).

    /usr/bin/python3 -I tools/build_sfx.py <source_root>

<source_root> must contain the extracted packs:
  Prepared SFX Library/  (The Free Firearm Sound Library, CC0)
  zombies/               (Zombies Sound Pack, CC0)
  Horror Sound Library/  (Little Robot Sound Factory, CC-BY 3.0)
  fleshy_fight_sounds/   (OGA-BY 3.0)
  qubodupImpact/         (CC0)
  Fantozzi-footsteps/    (CC0)
  gunreload1.wav, assaultriflereload1_0.wav, shotguncock_0.wav (CC0), crickets-oneloop.mp3 (CC0)

Writes Assets/Resources/Audio/<category>_<n>.ogg. Sfx.cs loads every clip in that folder
and groups variations by the text before the last underscore (e.g. "gun_pistol").
"""

import glob
import os
import subprocess
import sys

import numpy as np

RATE = 48000
SRC = sys.argv[1] if len(sys.argv) > 1 else "."
OUT = os.path.join(
    os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "Resources", "Audio"
)


def find(pattern):
    """First file under SRC matching a glob pattern (recursive), skipping macOS resource forks."""
    hits = [
        p
        for p in glob.glob(os.path.join(SRC, "**", pattern), recursive=True)
        if "__MACOSX" not in p
    ]
    if not hits:
        raise FileNotFoundError(pattern)
    return sorted(hits)[0]


def load(path, channels=2):
    """Decode any audio file to float32 [frames, channels] at RATE via ffmpeg."""
    raw = subprocess.run(
        [
            "ffmpeg",
            "-v",
            "error",
            "-i",
            path,
            "-f",
            "f32le",
            "-ac",
            str(channels),
            "-ar",
            str(RATE),
            "-",
        ],
        check=True,
        capture_output=True,
    ).stdout
    return np.frombuffer(raw, dtype=np.float32).reshape(-1, channels).copy()


def save(name, x, quality=6):
    """Encode float audio to Ogg Vorbis in the Resources folder."""
    os.makedirs(OUT, exist_ok=True)
    x = np.clip(x, -1.0, 1.0).astype(np.float32)
    path = os.path.join(OUT, name + ".ogg")
    subprocess.run(
        [
            "ffmpeg",
            "-v",
            "error",
            "-y",
            "-f",
            "f32le",
            "-ac",
            str(x.shape[1]),
            "-ar",
            str(RATE),
            "-i",
            "-",
            "-c:a",
            "libvorbis",
            "-q:a",
            str(quality),
            path,
        ],
        input=x.tobytes(),
        check=True,
    )
    print(f"  {name}.ogg  {len(x) / RATE:.2f}s")


def onsets(x, rel_db=-18.0, min_gap=0.45):
    """Sample indices where the 2 ms envelope jumps above (peak + rel_db). Used to slice single shots."""
    win = int(RATE * 0.002)
    env = np.abs(x).max(axis=1)
    env = env[: len(env) // win * win].reshape(-1, win).max(axis=1)
    thr = env.max() * 10 ** (rel_db / 20)
    out, last = [], -1e9
    for i, v in enumerate(env):
        if v >= thr and (i * win - last) > min_gap * RATE:
            out.append(i * win)
            last = i * win
    return out


def fade(x, fade_in=0.002, fade_out_frac=0.45):
    """Short fade-in (removes clicks) and a long exponential-ish fade-out so tails die naturally."""
    n = len(x)
    fi = max(1, int(RATE * fade_in))
    fo = max(1, int(n * fade_out_frac))
    g = np.ones(n, dtype=np.float32)
    g[:fi] = np.linspace(0, 1, fi)
    g[n - fo :] *= np.linspace(1, 0, fo) ** 2
    return x * g[:, None]


def normalize(x, peak_db=-1.0):
    p = np.abs(x).max()
    return x if p == 0 else x * (10 ** (peak_db / 20) / p)


def trim_silence(x, rel_db=-45.0):
    """Cut leading/trailing near-silence."""
    env = np.abs(x).max(axis=1)
    thr = env.max() * 10 ** (rel_db / 20)
    idx = np.where(env > thr)[0]
    return x if len(idx) == 0 else x[max(0, idx[0] - int(RATE * 0.005)) : idx[-1] + 1]


def gun(name, near_file, mid_file, length, tail_gain, count=3, pre=0.004):
    """
    Realistic outdoor gunshot: the close-mic shot gives the crack and punch, the mid-distance
    recording of the same gun is layered underneath as the echo/reflection tail.
    """
    near, mid = load(find(near_file)), load(find(mid_file))
    # Stricter detection for the distant take, whose echoes would otherwise count as shots.
    n_on, m_on = onsets(near), onsets(mid, rel_db=-8.0, min_gap=1.0)
    print(f"{name}: {len(n_on)} near shots, {len(m_on)} mid shots")
    L, p = int(length * RATE), int(pre * RATE)
    for i in range(min(count, len(n_on))):
        a = n_on[i] - p
        shot = near[a : a + L]
        shot = np.pad(shot, ((0, L - len(shot)), (0, 0)))
        if m_on:
            b = m_on[i % len(m_on)] - p
            tail = mid[b : b + L]
            tail = np.pad(tail, ((0, L - len(tail)), (0, 0)))
            delay = int(
                RATE * 0.012
            )  # reflections arrive a touch later than the direct sound
            tail = np.concatenate([np.zeros((delay, 2), np.float32), tail[:-delay]])
            shot = shot + tail * tail_gain
        save(f"{name}_{i}", normalize(fade(shot, fade_out_frac=0.5), -0.5))


def simple(name, files, peak_db=-1.0, mono=True, max_len=None, fade_frac=0.15):
    """Copy a list of clips as numbered variations: trim silence, optional length cap, fade, normalize."""
    for i, f in enumerate(files):
        x = trim_silence(load(find(f), 1 if mono else 2))
        if max_len:
            x = x[: int(max_len * RATE)]
        save(f"{name}_{i}", normalize(fade(x, fade_out_frac=fade_frac), peak_db))


def ambience():
    """Night loop: crickets bed + distant crows, crossfaded end-to-start so it loops seamlessly."""
    crick = load(find("crickets-oneloop.mp3"))
    crows = load(find("Ambience_MurderofCrows_00.wav"))
    n = len(crick)
    bed = normalize(crick, -14.0)
    crows = normalize(crows, -20.0)[: n // 2]
    start = n // 3
    bed[start : start + len(crows)] += crows
    xf = int(RATE * 1.5)  # loop crossfade
    head, tail = bed[:xf].copy(), bed[-xf:]
    ramp = np.linspace(0, 1, xf)[:, None]
    bed = bed[:-xf]
    bed[:xf] = head * ramp + tail * (1 - ramp)
    save("amb_night_0", bed, quality=4)


def main():
    print("source:", os.path.abspath(SRC), "-> out:", os.path.abspath(OUT))

    # --- Guns (real recordings, near + mid distance layers) ---
    gun(
        "gun_pistol", "A_42P.wav", "A_34P.wav", length=1.3, tail_gain=0.45
    )  # Colt 1911 .45
    gun(
        "gun_shotgun", "O_21P.wav", "O_17P.wav", length=1.9, tail_gain=0.5
    )  # Benelli Nova 12ga
    gun(
        "gun_rifle", "C_28P.wav", "C_31P.wav", length=1.0, tail_gain=0.35
    )  # AK-47 7.62x39

    # --- Weapon handling ---
    simple("reload_pistol", ["gunreload1.wav"], -3.0)
    simple("reload_rifle", ["assaultriflereload1_0.wav"], -3.0)
    simple("reload_shotgun", ["shotguncock_0.wav"], -3.0)
    dry = trim_silence(load(find("gunreload1.wav"), 1))[: int(RATE * 0.09)]
    save("dryfire_0", normalize(fade(dry, fade_out_frac=0.6), -6.0))

    # --- Bullet impacts ---
    simple(
        "impact_flesh",
        [
            "gun-1a.wav",
            "gun-1b.wav",
            "guns-arm-2a.wav",
            "guns-arm-2b.wav",
            "piercing-1a.wav",
            "piercing-arm-2a.wav",
            "qubodupImpactMeat01.ogg",
            "qubodupImpactMeat02.ogg",
        ],
        -2.0,
    )
    simple(
        "impact_headshot",
        [
            "Bonecrack_00.wav",
            "Bonecrack_01.wav",
            "Bonecrack_02.wav",
            "Bonecrack_03.wav",
        ],
        -1.0,
    )
    simple("impact_stone", ["qubodupImpactStone.ogg"], -6.0)
    simple("impact_metal", ["qubodupImpactMetal.ogg"], -6.0)
    simple("impact_wood", ["qubodupImpactWood.ogg"], -6.0)

    # --- Zombie voices (CC0 pack + horror library) ---
    simple(
        "zombie_moan",
        [
            "zombie-16.wav",
            "zombie-17.wav",
            "zombie-18.wav",
            "zombie-21.wav",
            "Zombie_00.wav",
            "Zombie_02.wav",
            "Zombie_04.wav",
        ],
        -1.0,
    )
    simple(
        "zombie_growl",
        [f"zombie-{i}.wav" for i in (1, 2, 4, 8, 9, 10, 12, 14, 15, 19, 20, 22, 23)],
        -1.0,
    )
    simple(
        "zombie_attack",
        [
            "Zombie_01.wav",
            "Zombie_03.wav",
            "zombie-24.wav",
            "zombie-5.wav",
            "zombie-11.wav",
            "zombie-3.wav",
        ],
        -1.0,
    )
    simple(
        "zombie_death",
        ["zombie-6.wav", "zombie-7.wav", "zombie-13.wav", "Zombie_02.wav"],
        -1.0,
        fade_frac=0.3,
    )
    simple(
        "monster_roar",
        [
            "Monster_00.wav",
            "Monster_01.wav",
            "Monster_02.wav",
            "Monster_03.wav",
            "Monster_06.wav",
        ],
        -1.0,
    )
    simple("wave_horde", ["Monster_05.wav"], -3.0, fade_frac=0.4)

    # --- Player ---
    simple(
        "step_concrete",
        [f"Fantozzi-Stone{s}{i}.ogg" for s in "LR" for i in (1, 2, 3)],
        -6.0,
    )
    simple(
        "step_drag", [f"Fantozzi-Sand{s}{i}.ogg" for s in "LR" for i in (1, 2, 3)], -6.0
    )
    simple(
        "player_hurt",
        ["Scream_Male_02.wav", "Scream_Male_01.wav"],
        -3.0,
        max_len=0.9,
        fade_frac=0.4,
    )
    simple("player_death", ["Scream_Male_00.wav"], -1.0)
    simple(
        "breath_scared",
        ["Breath_Scared_00.wav", "Breath_Scared_01.wav", "Breath_Scared_02.wav"],
        -6.0,
    )
    simple("game_over", ["Jingle_Lose_00.wav"], -3.0, mono=False)

    # --- Ambience ---
    ambience()


if __name__ == "__main__":
    main()
