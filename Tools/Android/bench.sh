#!/bin/bash
# Benchmark run on an Android device (Docs/BenchmarkFeature.md, the /adb skill).
#   bash Tools/Android/bench.sh <config.txt> [--install <apk> | --install-latest] [--timeout <s>] [--keep-app]
# Pushes the config as bench.txt, (re)starts the app (the menu loads the level, BenchRunner measures the stages),
# waits for bench/done.txt, then pulls everything into Builds/Bench/<time>-<config>/ (result.txt, summary.csv,
# screenshots, logcat.txt, device.txt) and prints result.txt. Exit 0 = ok, 1 = fail/crash/timeout.
# Presets: Tools/Android/bench/*.txt. Env: ADB, OUT (output dir).
export MSYS_NO_PATHCONV=1 # Git Bash would rewrite /sdcard/... into a Windows path
ADB="${ADB:-/e/Unity/6000.3.19f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb.exe}"
PKG=com.ciprosoft.crowds
DIR=/sdcard/Android/data/$PKG/files
cd "$(dirname "$0")/../.." || exit 1

cfg=""; apk=""; timeout=900; keep=0
while [ $# -gt 0 ]; do
  case "$1" in
    --install) apk="$2"; shift 2 ;;
    --install-latest) apk=$(ls -t Builds/Android/*.apk 2>/dev/null | head -1); shift ;;
    --timeout) timeout="$2"; shift 2 ;;
    --keep-app) keep=1; shift ;;
    *) cfg="$1"; shift ;;
  esac
done
[ -f "$cfg" ] || { echo "usage: bench.sh <config.txt> [--install <apk>|--install-latest] [--timeout s]"; exit 1; }

state=$("$ADB" get-state 2>&1)
[ "$state" = "device" ] || { echo "FAIL: no device ($state)"; exit 1; }

name=$(basename "$cfg" .txt)
out="${OUT:-Builds/Bench/$(date +%Y%m%d-%H%M%S)-$name}"
mkdir -p "$out"
cp "$cfg" "$out/config.txt"

if [ -n "$apk" ]; then
  echo ">>> install $apk"
  "$ADB" install -r "$apk" || { echo "FAIL: install"; exit 1; }
fi

temp() { "$ADB" shell dumpsys battery | tr -d '\r' | awk -F': ' '/temperature/ {printf "%.1f", $2/10}'; }
thermal() { "$ADB" shell dumpsys thermalservice 2>/dev/null | tr -d '\r' | awk -F': ' '/Thermal Status/ {print $2; exit}'; }

stay=$("$ADB" shell settings get global stay_on_while_plugged_in | tr -d '\r')
"$ADB" shell svc power stayon usb
"$ADB" shell input keyevent KEYCODE_WAKEUP
"$ADB" shell wm dismiss-keyguard >/dev/null 2>&1

"$ADB" shell am force-stop $PKG
"$ADB" shell rm -rf $DIR/bench $DIR/perf.txt
"$ADB" shell mkdir -p $DIR
"$ADB" push "$cfg" $DIR/bench.txt >/dev/null || { echo "FAIL: push"; exit 1; }
"$ADB" logcat -G 16M >/dev/null 2>&1
"$ADB" logcat -c

t0=$(temp); th0=$(thermal)
echo ">>> start $PKG ($name), battery ${t0}°C, thermal ${th0:-?}"
"$ADB" shell monkey -p $PKG -c android.intent.category.LAUNCHER 1 >/dev/null 2>&1

status=timeout
start=$(date +%s)
sleep 5
while [ $(( $(date +%s) - start )) -lt "$timeout" ]; do
  done_txt=$("$ADB" shell cat $DIR/bench/done.txt 2>/dev/null | tr -d '\r')
  if [ -n "$done_txt" ]; then status="$done_txt"; break; fi
  if [ -z "$("$ADB" shell pidof $PKG | tr -d '\r')" ]; then status="crash (process gone)"; break; fi
  sleep 3
done
t1=$(temp); th1=$(thermal)
elapsed=$(( $(date +%s) - start ))

"$ADB" pull $DIR/bench/. "$out/" >/dev/null 2>&1
"$ADB" logcat -d -s Unity:V > "$out/logcat.txt"
"$ADB" logcat -d -b crash > "$out/crash.txt" 2>/dev/null
[ -s "$out/crash.txt" ] || rm -f "$out/crash.txt"
[ "$keep" = 1 ] || "$ADB" shell am force-stop $PKG
"$ADB" shell settings put global stay_on_while_plugged_in "${stay:-0}"

{
  echo "device: $("$ADB" shell getprop ro.product.model | tr -d '\r'), android $("$ADB" shell getprop ro.build.version.release | tr -d '\r')"
  echo "battery: ${t0}°C -> ${t1}°C, thermal: ${th0:-?} -> ${th1:-?}"
  echo "status: $status, ${elapsed}s"
} > "$out/device.txt"

echo "=== $out"
cat "$out/device.txt"
grep -a -E "\[Bench\]|Exception|Error" "$out/logcat.txt" | grep -a -v "^\s*$" | cut -c1-400 | head -40
[ -f "$out/result.txt" ] && { echo "--- result.txt"; cat "$out/result.txt"; }
case "$status" in ok) exit 0 ;; *) echo "FAIL: $status"; exit 1 ;; esac
