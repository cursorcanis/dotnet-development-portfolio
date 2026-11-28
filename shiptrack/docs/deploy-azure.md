# Deploying ShipTrack to Azure

Nothing in this repository creates paid resources unless you run these steps. Read the costs section first.

## What gets created (`deploy/azure/main.bicep`)

| Local (docker compose) | Azure | Cost notes |
|---|---|---|
| Service containers | Azure Container Apps (Consumption) | Scale to zero; free monthly grant covers light demos |
| SQL Server | Azure SQL Database, serverless `GP_S_Gen5_1` ×2 | Auto-pauses after 60 min idle; billed per vCore-second when active |
| MongoDB | Azure Cosmos DB for MongoDB (serverless) | Pay per request unit consumed |
| Redis | Azure Cache for Redis Basic C0 | About $16/month, always on. Remove `ConnectionStrings__Redis` to skip it |
| RabbitMQ | Azure Service Bus Standard | About $10/month base |
| Aspire dashboard | Application Insights + Log Analytics | Pay per GB ingested; 30-day retention |
| Mailpit | Your SMTP relay (Azure Communication Services or SendGrid) | Optional |

Check current prices with the [Azure pricing calculator](https://azure.microsoft.com/pricing/calculator/). Delete the
resource group when you're done:

```powershell
az group delete -n rg-shiptrack-dev --yes
```

## One-time setup

1. **Publish images.** Merge to `main`. The `images` job in `shiptrack-ci.yml` pushes `ghcr.io/<owner>/shiptrack-*`.
   - In GitHub → Packages, make each package **public**, or give Container Apps registry credentials.
2. **Create a resource group:**

   ```powershell
   az group create -n rg-shiptrack-dev -l eastus2
   ```

3. **Set up GitHub → Azure OIDC.** This creates no long-lived secrets.

   ```powershell
   az ad app create --display-name shiptrack-github
   ```

   - In the portal, add a federated credential to that app: GitHub Actions, your repository, entity type *Environment*, name `dev`.
   - Grant it access to the resource group:

     ```powershell
     az role assignment create --assignee <appId> --role Contributor --scope /subscriptions/<sub>/resourceGroups/rg-shiptrack-dev
     ```

4. **Repository settings** (Settings → Secrets and variables → Actions):
   - Variables: `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`, `AZURE_RESOURCE_GROUP`
   - Secrets: `SQL_ADMIN_PASSWORD`, `JWT_SIGNING_KEY` (32+ random characters)

## Deploy

Actions → **shiptrack-deploy-azure** → *Run workflow* → choose `dev` and an image tag. The workflow:

1. Runs `az deployment group what-if` so you can review changes in the log.
2. Deploys the Bicep template.
3. Polls `GET /api/status` on the gateway until every service reports Healthy.

The outputs include `reactUrl`, `angularUrl` and `gatewayUrl`.

### Or from your machine

```powershell
$env:SQL_ADMIN_PASSWORD = "<strong password>"; $env:JWT_SIGNING_KEY = "<32+ chars>"
```

```powershell
az deployment group create -g rg-shiptrack-dev -f deploy/azure/main.bicep -p deploy/azure/main.dev.bicepparam -p imageTag=latest
```

## Azure DevOps instead of GitHub Actions

Import `deploy/azure-devops/azure-pipelines.yml`. Create these first:

- a workload-identity service connection `shiptrack-azure`
- a registry connection `shiptrack-acr`
- the variable group `shiptrack-secrets`
- an environment `shiptrack-dev`, with an approval check for gated deploys

## Hardening for production

- Use **Key Vault** references for Container Apps secrets instead of inline secrets.
- Use a VNet-integrated environment with **private endpoints** for SQL, Cosmos DB, Redis and Service Bus, and remove the `AllowAzureServices` firewall rule.
- Use **managed identities**: Entra ID authentication for SQL, and RBAC for Service Bus instead of SAS keys.
- Switch JWTs to asymmetric keys (see ADR 0003).
- Add an Azure Front Door / WAF in front of the gateway and frontends.
