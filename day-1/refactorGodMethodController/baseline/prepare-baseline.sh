#!/usr/bin/env bash
# Extracts the original, unmodified Day 1 controller from git history and prepares a compilable copy
# for the RED baseline test run. The preserved original is never edited; only generated/ is written.
set -euo pipefail

BASELINE_COMMIT="${BASELINE_COMMIT:-64c0278}"
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
repo_root="$(git -C "$here" rev-parse --show-toplevel)"
orig_path="day-1/refactorGodMethodController"
out="$here/generated"

rm -rf "$out"
mkdir -p "$out"

git -C "$repo_root" show "$BASELINE_COMMIT:$orig_path/OrderController.cs" > "$out/OrderController.original.txt"
git -C "$repo_root" show "$BASELINE_COMMIT:$orig_path/Program.cs" > "$out/Program.cs"

# The only change: a static class cannot be a generic type argument (CS0718).
sed 's/ILogger<OrderController> logger/ILogger<OrderControllerLogCategory> logger/' \
  "$out/OrderController.original.txt" > "$out/OrderController.cs"

changed_lines="$(diff "$out/OrderController.original.txt" "$out/OrderController.cs" | grep -c '^>' || true)"
if [[ "$changed_lines" != "1" ]]; then
  echo "Expected exactly 1 changed line in the baseline copy, found $changed_lines" >&2
  exit 1
fi

echo "Baseline prepared from $BASELINE_COMMIT ($(git -C "$repo_root" rev-parse "$BASELINE_COMMIT"))."
echo "Compile-only change applied to the copy:"
diff "$out/OrderController.original.txt" "$out/OrderController.cs" || true
