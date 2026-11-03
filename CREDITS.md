# Credits

Dead Zone uses these third-party assets. CC0 and Public Domain assets need no credit; they're listed anyway.
CC-BY and OGA-BY assets **require** this attribution.

## 3D models (via [Poly Pizza](https://poly.pizza))

| Asset | Author | License | Source |
|---|---|---|---|
| Zombie (walker / crawler / brute / The Butcher) | bachosoftdesign | CC-BY 3.0 | https://poly.pizza/m/xqEzosAVYX |
| Business Man, Casual Character, Worker (m), Hoodie Character, Animated Woman ×2, Woman Casual, Woman in Dress (turned civilians) | Quaternius | Public Domain (CC0) | https://poly.pizza/u/Quaternius |
| Worker (f, turned civilian) | Quaternius | CC-BY 3.0 | https://poly.pizza/m/E8079Ahx7k |
| Animated Zombie (runner) | Quaternius | CC-BY 3.0 | https://poly.pizza/m/jkrEvQZb8J |
| Fps Rig (arms + Glock 19, pistol view) | J-Toastie | CC-BY 3.0 | https://poly.pizza/m/uxko5LkGia |
| Fps Rig AKM (arms, rifle and shotgun view) | J-Toastie | CC-BY 3.0 | https://poly.pizza/m/U6l6wjxFhC |
| Glock | J-Toastie | CC-BY 3.0 | https://poly.pizza/m/q3lsX3tSta |
| Mossberg 590A1 | J-Toastie | CC-BY 3.0 | https://poly.pizza/m/eAh1oHY32T |
| AKM | J-Toastie | CC-BY 3.0 | https://poly.pizza/m/ZBBoDqAn0A |
| Dumpster | KolosStudios | CC-BY 3.0 | https://poly.pizza/m/ASkP8wjEGs |
| Shipping Container | Clint Chilcott | CC-BY 3.0 | https://poly.pizza/m/dlBoC4Wkzp2 |
| Broken Car, Police Car, Exploding Barrel, Street Light, Trash Bags, Tires, Barrier Large | Quaternius | Public Domain (CC0) | https://poly.pizza/u/Quaternius |

## Unity Asset Store packs (free, Standard Unity Asset Store EULA, not redistributed in this repo)

| Pack | Publisher | Used for |
|---|---|---|
| FREE Zombie Male AAB | Studio New Punch | "Rotting man" |
| FREE Shirtless Zombie | Studio New Punch | "Shirtless man", brutes |
| Free Female Zombie | AisenCorporation | Female zombie |
| Zombie | Pxltiger | 3 male bodies + walk/run/attack/fall-death animations |
| Modern Zombie Free | Artalasky | "Bald man" |
| City People FREE Samples | Denys Almaral | Turned civilians: men, women, policewoman, doctor, worker, elderly woman, two children |
| Zombie Monster Animations FREE | Kevin Iglesias | Humanoid zombie walk/attack/damage/death/idle (retargeted onto every body) |

## Music (all CC0 / public domain, via OpenGameArt)

| In game | Track | Author | Source |
|---|---|---|---|
| Title / bestiary | Tragic ambient main menu | HaelDB | https://opengameart.org/content/tragic-ambient-main-menu |
| Wave (calm) | Post Apocalyptic Wastelands [Loop Ready] | Juhani Junkala (SubspaceAudio) | https://opengameart.org/content/horror-atmosphere |
| Horde close | Zombies' March | yd | https://opengameart.org/content/zombies-march |
| The Butcher | Boss Battle #2 [Symphonic Metal] (loop) | nene | https://opengameart.org/content/boss-battle-2-symphonic-metal |
| Between waves | Last Fight – Dead Z. Pandemic (loop) | TAD | https://opengameart.org/content/last-fight-dead-z-pandemic |
| Game over | The End of Pandemic (piano) | TAD | https://opengameart.org/content/the-end-dead-z-pandemic |

`tools/build_music.sh` converts them to loudness-normalised Ogg files in `Assets/Resources/Music/`.

## Textures

| Asset | Author | License | Source |
|---|---|---|---|
| asphalt_02, concrete_wall_003 | Poly Haven | CC0 | https://polyhaven.com/textures |

## Sound

| Asset | Author | License | Source |
|---|---|---|---|
| The Free Firearm Sound Library (1911, Benelli Nova, AK-47 recordings) | bart / The Free Firearm Sound Library | CC0 | https://opengameart.org/content/the-free-firearm-sound-library |
| Zombies Sound Pack | artisticdude | CC0 | https://opengameart.org/content/zombies-sound-pack |
| Horror Sound Effects Library (zombie/monster voices, bone cracks, screams, breathing, crows ambience, lose jingle) | Little Robot Sound Factory, www.littlerobotsoundfactory.com | CC-BY 3.0 | https://opengameart.org/content/horror-sound-effects-library |
| Fleshy Fight Sounds: "Additional Sound FX by Will Leamon" | Will Leamon | OGA-BY 3.0 | https://opengameart.org/content/fleshy-fight-sounds |
| Impact (stone/metal/wood/meat) | qubodup | CC0 | https://opengameart.org/content/impact |
| Fantozzi's Footsteps (Grass/Sand & Stone) | qubodup (from Fantozzi on freesound) | CC0 | https://opengameart.org/content/fantozzis-footsteps-grasssand-stone |
| Gun reload sounds | SpringySpringo | CC0 | https://opengameart.org/content/gun-reload-sounds |
| Crickets Ambient Noise (loopable) | Wolfgang_ (Ted Kerr) | CC0 | https://opengameart.org/content/crickets-ambient-noise-loopable |

`tools/build_sfx.py` cuts, layers and normalizes the raw recordings into the clips in `Assets/Resources/Audio/`.
The wind bed, wave horn, UI blips and brass-casing tinks are synthesized in code (`Sfx.cs`).

## Fonts (SIL Open Font License 1.1, licence texts in Assets/Resources/Fonts/)
- Creepster (Sideshow), Nosifer (Typomondo), Butcherman (Typomondo), Eater (Typomondo) — gory headings, from Google Fonts (github.com/google/fonts)
- Bebas Neue (Dharma Type, OFL 1.1) — menu buttons, labels and values
- Special Elite (Astigmatic, Apache License 2.0) — menu hints and descriptions
