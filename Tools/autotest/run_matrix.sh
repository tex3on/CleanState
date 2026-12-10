#!/usr/bin/env bash
# Runs autotest scripts over resolutions and languages: bash Tools/autotest/run_matrix.sh "smoke ui_tour" "1280x720 1920x1080" "en ru"
# usage: matrix.sh "script1 script2" "1280x720 1920x1080" "en ru"  -> summary lines "script res lang EXIT dir"
cd /c/Unity/CleanState
for sc in $1; do for res in $2; do for lang in $3; do
  if [ "$lang" = "ru" ]; then export GS_LANG=ru; else unset GS_LANG; fi
  out=$(powershell -ExecutionPolicy Bypass -File Tools/autotest/run.ps1 -Script $sc -Resolution $res 2>&1); code=$?
  dir=$(echo "$out" | grep -o 'Tools\\autotest\\out\\[0-9-]*' | tail -1)
  echo "$sc $res $lang EXIT=$code $dir $(echo "$out" | grep -E 'AUTOTEST|FAIL' | tail -2 | tr '\n' ' ')"
done; done; done
