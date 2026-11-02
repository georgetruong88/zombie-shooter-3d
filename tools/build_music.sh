#!/usr/bin/env bash
# Convert the downloaded CC0 soundtrack (see CREDITS.md) into Assets/Resources/Music/<role>.ogg.
# Every track is loudness-normalised (EBU R128, -18 LUFS) so cross-fades don't jump in volume.
# Audio stream only (-map 0:a:0 -vn): some MP3s carry cover art, which would become a Theora video stream
# and make Unity import the .ogg as a VideoClip.
#   tools/build_music.sh <download_dir>
set -eu
SRC=${1:?usage: build_music.sh <download_dir>}
OUT="$(cd "$(dirname "$0")/.." && pwd)/Assets/Resources/Music"
mkdir -p "$OUT"

# role  <- source file (relative to SRC)
conv() {
  local role=$1 src=$2
  ffmpeg -v error -y -i "$SRC/$src" -map 0:a:0 -vn -af "loudnorm=I=-18:TP=-1.5:LRA=11" -ar 44100 -ac 2 -c:a libvorbis -q:a 5 "$OUT/$role.ogg"
  printf "  %-9s %6.1fs  <- %s\n" "$role" "$(ffprobe -v error -show_entries format=duration -of csv=p=0 "$OUT/$role.ogg")" "$src"
}

conv menu     "ambientmain_0.ogg"                                            # Tragic ambient main menu (HaelDB)
conv wave     "Juhani Junkala - Post Apocalyptic Wastelands [Loop Ready].ogg"  # SubspaceAudio
conv danger   "ZombiesAreComing.ogg"                                          # Zombies' March (yd)
conv boss     "boss/boss_battle_#2_metal_loop.wav"                            # Boss Battle #2 (nene), seamless loop part
conv break    "Last fight_Dead Z. Pandemic (loop)_1.mp3"                      # Last Fight (TAD)
conv gameover "End of Zombie Pandemic  piano.mp3"                             # The End of Pandemic (TAD)
