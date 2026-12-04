# Deploying to Azure

LagerFlow runs on **Azure Container Apps** with **Azure SQL**. The infrastructure is code
([`infra/main.bicep`](../infra/main.bicep)), and GitHub Actions deploys every push to `main`.

```
internet ──https──> web (nginx + Angular) ──> api ──> Azure SQL (Basic)
                                               worker + RabbitMQ sidecar ──> fake ERP
```

| Choice | Why |
|---|---|
| Container Apps, not App Service | The same images as `docker compose`. Web scales to zero when idle. |
| Azure SQL **Basic** (~5 USD/month) | The serverless free tier pauses when idle, but the worker polls the outbox every few seconds, so it would never pause and would use up the free quota in days. |
| RabbitMQ as a **sidecar** of the worker | Only the worker talks to the broker (the API writes to the outbox table), so it needs no ingress or app of its own. Trade-off: no disk. The outbox is the source of truth; in production this would be Azure Service Bus. |
| API with **internal** ingress | Only nginx can reach it. The browser talks to one origin, so there is no CORS and the refresh cookie stays first-party. |
| Deploy with **OIDC** | A managed identity with a federated credential for `repo:korkmazdev/LagerFlow:ref:refs/heads/main`, with Contributor on the resource group only. GitHub stores no Azure password. |
| Images on GitHub Container Registry | Free for public repositories, and each image is tagged with the commit SHA. |

Expected cost is about 5–15 USD/month: SQL Basic, plus the worker and API, which always run;
the rest fits in the Container Apps free grant. That fits within Azure for Students credit,
and nothing is charged when the credit runs out.

## First-time setup

1. **Images.** Push to `main`. CI builds and pushes `lagerflow-api`, `-web`, `-worker` and
   `-fake-erp` to `ghcr.io/korkmazdev`. Then set each package to public: GitHub → your profile
   → Packages → package → Package settings → Change visibility → Public.
2. **Azure.** In the portal, open **Cloud Shell** (Bash) and run:
   ```bash
   git clone https://github.com/korkmazdev/LagerFlow.git && cd LagerFlow && ./infra/setup.sh
   ```
   This generates the secrets (they stay in Cloud Shell and Container Apps secrets), deploys the
   Bicep file, and prints the URL, the admin password and three ids.
3. **CI/CD.** Add the three ids as repository *variables* (not secrets): `AZURE_CLIENT_ID`,
   `AZURE_TENANT_ID` and `AZURE_SUBSCRIPTION_ID`. From then on every push to `main` builds,
   deploys and smoke-tests.

Remove everything with `az group delete -n lagerflow`.
