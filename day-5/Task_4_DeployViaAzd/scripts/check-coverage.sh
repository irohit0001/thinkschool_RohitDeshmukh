#!/usr/bin/env bash
# Merges every project's Cobertura report and fails when line coverage is below the threshold.
# Usage: scripts/check-coverage.sh [threshold-percent]   (default 70)
set -euo pipefail

threshold="${1:-70}"
reports="TestResults/**/coverage.cobertura.xml"
out="CoverageReport"

dotnet tool install --global dotnet-reportgenerator-globaltool --version 5.4.5 >/dev/null 2>&1 || true
export PATH="$PATH:$HOME/.dotnet/tools"

reportgenerator "-reports:$reports" "-targetdir:$out" "-reporttypes:TextSummary;MarkdownSummaryGithub;Cobertura" >/dev/null

line=$(grep -E '^\s*Line coverage:' "$out/Summary.txt" | sed -E 's/.*: *([0-9.]+)%.*/\1/')
echo "Line coverage: ${line}% (required: ${threshold}%)"

if [ -n "${GITHUB_STEP_SUMMARY:-}" ] && [ -f "$out/SummaryGithub.md" ]; then
  { echo "### Coverage"; echo; echo "Line coverage **${line}%**, required **${threshold}%**."; echo; cat "$out/SummaryGithub.md"; } >> "$GITHUB_STEP_SUMMARY"
fi

if awk -v l="$line" -v t="$threshold" 'BEGIN { exit !(l+0 < t+0) }'; then
  echo "::error::Coverage ${line}% is below the ${threshold}% threshold."
  exit 1
fi
