#!/usr/bin/env bash
# One-time setup of LagerFlow in Azure. Run it in Azure Cloud Shell (Bash):
#
#   git clone https://github.com/korkmazdev/LagerFlow.git && cd LagerFlow && ./infra/setup.sh
#
# Safe to run again: it reuses the secrets it generated the first time.
set -euo pipefail

RG=lagerflow
# Student subscriptions only allow Container Apps in some regions. If the deploy says
# "cannot create Container App Environments in region ...", run again with another one:
#   LOCATION=norwayeast ./infra/setup.sh     (allowed: az policy assignment list --query "[].parameters.listOfAllowedLocations.value" -o tsv)
LOCATION=${LOCATION:-norwayeast}
SQL_LOCATION=${SQL_LOCATION:-swedencentral}   # may differ: SQL capacity is per region too
SECRETS=~/.lagerflow-secrets          # Cloud Shell keeps $HOME between sessions

# Secrets are generated here and never leave Azure (they go into Container Apps secrets).
# Kept in a file so a re-run uses the SAME values: a new MFA key would make every
# stored 2FA secret unreadable, a new JWT key would sign everyone out.
if [ ! -f "$SECRETS" ]; then
  umask 077
  rand() { openssl rand -base64 48 | tr -d '/+=' | cut -c1-"$1"; }
  cat > "$SECRETS" <<EOF
SQL_PASSWORD='Aa1!$(rand 30)'
JWT_KEY='$(rand 64)'
MFA_KEY='$(openssl rand -base64 32)'
ADMIN_PASSWORD='$(rand 20)'
RABBIT_PASSWORD='$(rand 32)'
ERP_KEY='$(rand 40)'
EOF
  echo "Generated new secrets in $SECRETS"
fi
# shellcheck disable=SC1090
source "$SECRETS"

echo "Registering resource providers (first time takes a minute)..."
for p in Microsoft.App Microsoft.OperationalInsights Microsoft.Sql Microsoft.ManagedIdentity; do
  az provider register -n "$p" -o none
done

# the group is only a folder; its own region doesn't matter, the resources go to $LOCATION
az group show -n "$RG" -o none 2>/dev/null || az group create -n "$RG" -l "$LOCATION" -o none

echo "Deploying infra/main.bicep: apps in $LOCATION, SQL in $SQL_LOCATION (5-10 minutes)..."
out=$(az deployment group create -g "$RG" -f infra/main.bicep \
  --parameters location="$LOCATION" sqlLocation="$SQL_LOCATION" sqlAdminPassword="$SQL_PASSWORD" jwtSigningKey="$JWT_KEY" mfaEncryptionKey="$MFA_KEY" \
               adminPassword="$ADMIN_PASSWORD" rabbitMqPassword="$RABBIT_PASSWORD" erpApiKey="$ERP_KEY" \
  --query properties.outputs -o json)

val() { echo "$out" | python3 -c "import sys,json; print(json.load(sys.stdin)['$1']['value'])"; }

cat <<EOF

Done. LagerFlow runs at: $(val url)

Admin login:  admin@lagerflow.local / $ADMIN_PASSWORD
(stored in $SECRETS - keep it private, don't paste it into the README)

Last step - let GitHub Actions deploy on every push. In GitHub:
  Settings -> Secrets and variables -> Actions -> Variables -> New repository variable

  AZURE_CLIENT_ID        $(val deployerClientId)
  AZURE_TENANT_ID        $(val tenantId)
  AZURE_SUBSCRIPTION_ID  $(val subscriptionId)

These are ids, not secrets: GitHub signs in with a short-lived OIDC token, no password.
EOF
