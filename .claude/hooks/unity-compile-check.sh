#!/usr/bin/env bash
# Stop hook: typecheck the C# projects Unity generated (GS.Core, GS.Game, GS.Editor, GS.Tests...) before Claude Code may finish.
# Uses the *.csproj files Unity writes into the project root (NOT Unity.exe -batchmode: Unity locks the folder while the Editor is open).
# Blocks (exit 2) ONLY on real C# compiler errors ("error CS"). Environment problems never block, but are SAID OUT LOUD on stderr:
# a check that silently does nothing is worse than no check.
# Known gap: a brand-new .cs file is not checked until Unity regenerates the csproj (focus the Unity window once).

shopt -s nullglob
PROJS=( ./*.csproj )

if [ ${#PROJS[@]} -eq 0 ]; then
  echo "unity-compile-check: SKIPPED - no *.csproj in project root (open the project in Unity once so it generates them)." >&2
  exit 0
fi
if ! command -v dotnet >/dev/null 2>&1 || [ -z "$(dotnet --list-sdks 2>/dev/null)" ]; then
  echo "unity-compile-check: SKIPPED - no .NET SDK installed (winget install Microsoft.DotNet.SDK.8). Compile errors are NOT being checked." >&2
  exit 0
fi

ERRS=""
FAILED_TOOLING=0
for p in "${PROJS[@]}"; do
  OUT=$(dotnet build "$p" -nologo -v q 2>&1); RC=$?
  E=$(printf '%s\n' "$OUT" | grep -F "error CS")
  if [ -n "$E" ]; then ERRS="$ERRS"$'\n'"$E"; elif [ $RC -ne 0 ]; then FAILED_TOOLING=1; fi
done

ERRS=$(printf '%s\n' "$ERRS" | sed '/^$/d' | sort -u | head -n 30)
if [ -n "$ERRS" ]; then
  { echo "COMPILE FAILED - do not stop. Fix these C# errors, then finish:"; printf '%s\n' "$ERRS"; } >&2
  exit 2
fi
[ $FAILED_TOOLING -eq 1 ] && echo "unity-compile-check: build tooling failed but no C# errors found - not blocking." >&2
exit 0
