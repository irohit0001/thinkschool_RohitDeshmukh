#!/usr/bin/env bash
# Calls the running API with a real Entra access token from the Azure CLI.
# Usage: ./scripts/entra-curl.sh <api-client-id> [base-url]
# First:  az login --tenant <tenant-id> --scope api://<api-client-id>/access_as_user
# Writing needs the quotes.write scope or role in the token; without it the POST returns 403.
# The token is never printed. Paste the output as proof.
set -euo pipefail

client_id="${1:?usage: entra-curl.sh <api-client-id> [base-url]}"
base_url="${2:-http://localhost:5071}"

token="$(az account get-access-token --resource "api://${client_id}" --query accessToken -o tsv)"

echo "# Token claims (token itself not shown)"
TOKEN="$token" python3 -c '
import base64, json, os
body = os.environ["TOKEN"].split(".")[1]
claims = json.loads(base64.urlsafe_b64decode(body + "=" * (-len(body) % 4)))
for name in ("iss", "aud", "ver", "scp", "roles"):
    if name in claims:
        print(name, "=", claims[name])
'

echo
echo "# curl -i -X POST ${base_url}/api/quotes   (no token)"
curl -sS -i -X POST "${base_url}/api/quotes" -H 'Content-Type: application/json' \
  -d '{"author":"Ada","text":"No token"}'
echo
echo
echo "# curl -i -X POST ${base_url}/api/quotes -H 'Authorization: Bearer <entra token>'"
# The header goes through stdin so the token does not appear in the process list.
printf 'header = "Authorization: Bearer %s"\n' "$token" |
  curl -sS -i -K - -X POST "${base_url}/api/quotes" -H 'Content-Type: application/json' \
    -d '{"author":"Ada","text":"Created with an Entra token"}'
echo
