#!/usr/bin/env bash
# Sends 20 rounds of requests to the deployed QuotesApi so App Insights has data to query.
BASE=https://quotes-api.gentlebeach-bc7f03ed.centralindia.azurecontainerapps.io
for i in $(seq 1 20); do
  curl -s -o /dev/null -w "$i  health      %{http_code}  %{time_total}s\n" $BASE/health
  curl -s -o /dev/null -w "$i  list        %{http_code}  %{time_total}s\n" $BASE/api/quotes
  curl -s -o /dev/null -w "$i  list page   %{http_code}  %{time_total}s\n" "$BASE/api/quotes?page=2&size=5"
  curl -s -o /dev/null -w "$i  quote 404   %{http_code}  %{time_total}s\n" $BASE/api/quotes/99999
  curl -s -o /dev/null -w "$i  coll 404    %{http_code}  %{time_total}s\n" $BASE/api/collections/$(uuidgen)/quotes
  curl -s -o /dev/null -w "$i  post no tok %{http_code}  %{time_total}s\n" -X POST -H "Content-Type: application/json" -d '{"author":"a","text":"b"}' $BASE/api/quotes
done
