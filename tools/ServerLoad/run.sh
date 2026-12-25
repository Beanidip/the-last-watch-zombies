#!/usr/bin/env bash
# Boot a real dedicated server twice with the freshly built mod and a QA mod
# that plays through a day with stand-in players, then report every "QA" line.
# Usage: tools/ServerLoad/run.sh <VintageStoryPath> <mod zip> <mod dll> [players] [worldtype]
# Fails on any exception or error that names the mod, or when the run does not finish.
set -uo pipefail
VS="$(realpath "$1")"; ZIP="$(realpath "$2")"; DLL="$(realpath "$3")"; PLAYERS="${4:-300}"; TYPE="${5:-superflat}"
HERE="$(cd "$(dirname "$0")" && pwd)"
WORK="$(mktemp -d)"; DATA="$WORK/data"; mkdir -p "$DATA/Mods" "$WORK/qa"
dotnet build "$HERE/ServerLoad.csproj" -c Release -o "$WORK/qa" "-p:VintageStoryPath=$VS" "-p:ModDll=$DLL" -p:BaseIntermediateOutputPath="$WORK/obj/" -v q -nologo > "$WORK/build.log" 2>&1 || { cat "$WORK/build.log"; exit 1; }
mkdir -p "$DATA/Mods/lastwatchqa"
cp "$WORK/qa/LastWatchQa.dll" "$HERE/modinfo.json" "$DATA/Mods/lastwatchqa/"
cp "$ZIP" "$DATA/Mods/"
cd "$VS"
timeout 60 dotnet VintagestoryServer.dll --dataPath "$DATA" --genconfig > "$WORK/gen.log" 2>&1
python3 - "$DATA/serverconfig.json" "$TYPE" <<'P'
import json,sys
p=sys.argv[1]; c=json.load(open(p))
c["AdvertiseServer"]=False; c["VerifyPlayerAuth"]=False; c["Upnp"]=False
c["WorldConfig"].update(WorldName="qa",Seed="20261225",PlayStyle="surviveandbuild",WorldType=sys.argv[2])
json.dump(c,open(p,"w"),indent=1)
P
status=0
for boot in 1 2; do
  QA_PLAYERS="$PLAYERS" QA_BOOT=$boot timeout 420 dotnet VintagestoryServer.dll --dataPath "$DATA" < <(sleep 410) > "$WORK/boot$boot.log" 2>&1 &
  pid=$!; wait $pid; code=$?
  echo "=== boot $boot ended with $code"
  grep -h -o "QA .*" "$WORK/boot$boot.log" | sed "s/^QA //"
  grep -q "QA DONE" "$WORK/boot$boot.log" || { echo "::error::boot $boot did not finish"; status=1; tail -40 "$WORK/boot$boot.log"; }
  grep -h -i -A4 "exception\|QA FAIL\|\[Error\]" "$WORK/boot$boot.log" | grep -v "^--" | head -60 > "$WORK/bad"
  grep -q -i "QA FAIL\|seventhnight\|LastWatch\|TheLastWatch" "$WORK/bad" && { echo "::error::errors that name the mod"; status=1; }
  [[ -s "$WORK/bad" ]] && { echo "--- errors in the log"; cat "$WORK/bad"; }
  grep -h -i "tick time\|average" "$WORK/boot$boot.log" | head -6
done
exit $status
