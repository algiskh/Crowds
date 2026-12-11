#!/bin/bash
# Compile / build through the Unity Editor that is open on the project (AgentBuildBridge, Docs/BenchmarkFeature.md).
#   bash Tools/Android/editor_build.sh compile|build-dev|build-release[-gles3] [timeout_s]   (-gles3: GLES3 instead of Vulkan for that build)
#   bash Tools/Android/editor_build.sh "menu:Tools/Crowds/Content/Build Weapon Models"   (run an Editor menu item, Editor open only)
# The Editor must have compiled AgentBuildBridge once (focus it after the first checkout). If the Editor is closed,
# falls back to batch mode (Unity.exe -batchmode ... AndroidBuild.BuildFromCommandLine). Prints result.txt; exit 0 = ok.
cd "$(dirname "$0")/../.." || exit 1
req="${1:-compile}"; timeout="${2:-1800}"
B=Temp/AgentBridge
UNITY="${UNITY:-/e/Unity/6000.3.19f1/Editor/Unity.exe}"

if ! tasklist //FI "IMAGENAME eq Unity.exe" 2>/dev/null | grep -qi unity.exe || [ ! -f Temp/UnityLockfile ]; then
  case "$req" in compile|menu:*) echo "Editor closed: $req needs the open Editor"; exit 1;; esac
  echo ">>> Editor closed: batch mode build"
  flags=""; [ "$req" = build-release ] && flags="-release"
  "$UNITY" -batchmode -quit -projectPath "$(pwd -W)" -logFile Temp/agent_batch_build.log \
    -executeMethod Crowds.EditorTools.AndroidBuild.BuildFromCommandLine $flags
  code=$?
  grep -E "\[AndroidBuild\]|error CS" Temp/agent_batch_build.log | tail -20
  exit $code
fi

mkdir -p $B
rm -f $B/result.txt
echo "$req" > $B/request.txt
start=$(date +%s); last=""
while [ $(( $(date +%s) - start )) -lt "$timeout" ]; do
  if [ -f $B/result.txt ] && [ ! -f $B/request.txt ]; then
    cat $B/result.txt
    grep -q "^status=ok" $B/result.txt && exit 0 || exit 1
  fi
  s=$(cat $B/status.txt 2>/dev/null)
  [ "$s" != "$last" ] && { echo "... ${s:-waiting for the Editor (focus Unity once if this never changes)}"; last="$s"; }
  sleep 3
done
echo "FAIL: timeout (${timeout}s), status: $(cat $B/status.txt 2>/dev/null)"
exit 1
