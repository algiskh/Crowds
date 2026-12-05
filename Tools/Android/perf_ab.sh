#!/bin/bash
# Live render A/B on an Android device (Docs/MobilePerf.md, Docs/HitchMonitor.md).
# Needs a Development build with HitchMonitor ([Perf] summaries every 5 s) + DevPerfOverrides (perf.txt).
# Usage: stand still in a level, then: bash Tools/Android/perf_ab.sh   (STEP=seconds per step, default 16)
ADB="${ADB:-/e/Unity/6000.3.19f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb.exe}"
DIR=/sdcard/Android/data/com.ciprosoft.crowds/files
STEP=${STEP:-16}
# name|perf.txt lines (\n-separated); empty = build settings
steps=(
  "baseline|"
  "all off|post=0\nshadows=0\ndecals=0\nhdr=0"
  "all off, scale 0.4 linear|upscale=linear\nscale=0.4\npost=0\nshadows=0\ndecals=0\nhdr=0"
  "baseline again|"
)
"$ADB" logcat -G 16M >/dev/null 2>&1
"$ADB" logcat -c
for s in "${steps[@]}"; do
  name="${s%%|*}"; body="${s#*|}"
  if [ -z "$body" ]; then "$ADB" shell rm -f $DIR/perf.txt; else printf "$body\n" | "$ADB" shell "cat > $DIR/perf.txt"; fi
  echo ">>> $name"; sleep "$STEP"
done
"$ADB" shell rm -f $DIR/perf.txt
"$ADB" logcat -d -s Unity:V | grep -a -E "\[Perf\]|\[PerfTweak\]|  render:|  device:|  engine avg:|  systems avg:" | cut -c19-
