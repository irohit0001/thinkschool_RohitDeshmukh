#!/usr/bin/env bash
# Day 5 — Azure Container Apps fundamentals.
# Creates the resource group and the Container Apps environment the next pieces deploy QuotesApi into.
# Run once. Needs: az login, and the Azure for Students region policy allows centralindia.
set -euo pipefail

RG=thinkschool-rg
ENV=thinkschool-env
LOCATION=centralindia

# One-time per machine / subscription.
az extension add -n containerapp --upgrade -y
az provider register -n Microsoft.App --wait

# The resource group: everything for this course lives here, so one "az group delete" cleans it all up.
az group create -n "$RG" -l "$LOCATION"

# The environment: the shared boundary (networking, logging) that container apps run inside.
# With no --logs-workspace-id, Azure creates a Log Analytics workspace in the same group for the apps' logs.
az containerapp env create -n "$ENV" -g "$RG" -l "$LOCATION"

az containerapp env show -n "$ENV" -g "$RG" -o json > env-show.json

# Clean up when the course is done (deletes the environment, its workspace and any apps):
#   az group delete -n thinkschool-rg --yes --no-wait
