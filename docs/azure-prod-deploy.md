# Azure Prod Deploy Guide

This guide documents deployment requirements for .github/workflows/deploy-azure-prod.yaml.

The prod workflow is slot-based and deploys production architecture components:
- Staging slots with swap for API and web
- Azure Front Door in front of web and API routes
- API Management in front of API app
- Log Analytics and Application Insights
- Front Door WAF policy in prevention mode

## Infrastructure Diagram

```mermaid
flowchart LR
		GH[GitHub Actions\nDeploy Azure Prod] --> OIDC[Azure OIDC Login]
		OIDC --> RG[Azure Resource Group]

		subgraph EDGE[Global Edge]
			FD[Azure Front Door\nStandard]
			WAF[Front Door WAF Policy\nPrevention]
			FD --- WAF
		end

		subgraph HOST[Application Hosting]
			PLAN[App Service Plan\nP1v3 x2]
			WEBP[Web App\nProduction]
			WEBS[Web App Slot\nStaging]
			APIP[API App\nProduction]
			APIS[API App Slot\nStaging]
			PLAN --> WEBP
			PLAN --> WEBS
			PLAN --> APIP
			PLAN --> APIS
		end

		subgraph INTEGRATION[API and Observability]
			APIM[API Management\nStandard]
			LAW[Log Analytics Workspace]
			AI[Application Insights]
			AI --> LAW
		end

		DB[(Azure SQL Database)]

		GH --> APIS
		GH --> WEBS
		GH --> SWAP[Slot Swap]
		SWAP --> APIP
		SWAP --> WEBP
		GH --> MIG[EF Core Migrations]
		MIG --> DB

		U[Users] --> FD
		FD --> WEBP
		FD --> APIM
		APIM --> APIP
		APIP --> DB
		APIP --> AI
		WEBP --> AI
```

## What The Workflow Does
1. Signs in to Azure using OIDC.
2. Deploys infra/azure/main.bicep with production parameters.
3. Publishes API and web artifacts.
4. Deploys to staging slots.
5. Runs EF Core migrations.
6. Smoke tests staging endpoints.
7. Swaps staging to production.
8. Smoke tests Front Door endpoint.

## Production Infrastructure Parameters
The workflow passes these production-focused values:
- appServicePlanSkuName=P1v3
- appServicePlanSkuTier=PremiumV3
- appServicePlanCapacity=2
- enableObservability=true
- enableApiManagement=true
- apiManagementSkuName=Standard
- apiManagementSkuCapacity=1
- enableFrontDoor=true
- frontDoorSkuName=Standard_AzureFrontDoor
- enableFrontDoorDnsRecords=true
- frontDoorEnableGeoAllowList=false (safe default)
- frontDoorEnableApiUserAgentBlock=true
- logRetentionInDays=30

With `enableFrontDoorDnsRecords=true`, the Bicep deployment also reconciles DNS records in the configured Azure DNS zone:
- Apex (`@`) as an alias A record to the Front Door endpoint resource.
- `www` as a CNAME to the Front Door endpoint hostname.

WAF safety defaults in the production deployment:
- Country allow-list is configurable and disabled by default (`frontDoorEnableGeoAllowList=false`).
- API automation user-agent blocking is enabled and scoped to `/api/` routes only.
- CI smoke tests continue to bypass WAF via `X-CI-Bypass` header.

## Required GitHub Variables
- AZURE_CLIENT_ID
- AZURE_TENANT_ID
- AZURE_SUBSCRIPTION_ID
- AZURE_RESOURCE_GROUP (optional)
- API_AUTH_AUTHORITY
- API_AUTH_AUDIENCE
- GOOGLE_CLIENT_ID
- AZURE_AD_CLIENT_ID
- AZURE_AD_TENANT_ID
- NEXTAUTH_URL
- NEXT_PUBLIC_API_URL
- FRONT_DOOR_ROOT_DOMAIN_HOSTNAME (optional, default `mylearningbank.com`)
- FRONT_DOOR_WWW_DOMAIN_HOSTNAME (optional, default `www.mylearningbank.com`)
- FRONT_DOOR_DNS_ZONE_RESOURCE_ID (optional, default LearningBank `mylearningbank.com` DNS zone resource ID)
- FRONT_DOOR_DNS_ZONE_NAME (optional, default `mylearningbank.com`)
- FRONT_DOOR_ENABLE_GEO_ALLOW_LIST (optional, default `false`)
- FRONT_DOOR_ALLOWED_COUNTRIES_JSON (optional JSON array, default `["US"]`)
- FRONT_DOOR_ENABLE_API_USER_AGENT_BLOCK (optional, default `true`)
- FRONT_DOOR_BLOCKED_API_USER_AGENTS_JSON (optional JSON array of blocked substrings)
- FRONT_DOOR_WAF_LOG_ANALYTICS_WORKSPACE_ID (optional, enables post-deploy WAF/access diagnostics query)
- API_MANAGEMENT_PUBLISHER_EMAIL (optional, default fallback exists)
- API_MANAGEMENT_PUBLISHER_NAME (optional, default fallback exists)

## Optional GitHub Variables
- PLATFORM_ADMIN_SUBJECT_IDS_JSON (JSON array, default `[]`)
- PLATFORM_ADMIN_GROUP_IDS_JSON (JSON array, default `[]`)

Example values:
- PLATFORM_ADMIN_SUBJECT_IDS_JSON=`["google-oauth2|1234567890"]`
- PLATFORM_ADMIN_GROUP_IDS_JSON=`["11111111-2222-3333-4444-555555555555"]`

## Required GitHub Secrets
- AUTH_SECRET
- GOOGLE_CLIENT_SECRET
- AZURE_AD_CLIENT_SECRET

## Database Authentication (Managed Identity)
The Azure SQL server and serverless database are **provisioned by the Bicep
deployment** (server `learningbank-sql-prod`, database `learningbank`); their
FQDN and name are deployment outputs, not stored variables. The API connects
passwordlessly via its system-assigned managed identity
(`Authentication=Active Directory Default`); no SQL credentials are stored or
placed in Key Vault.

A user-assigned managed identity (`learningbank-sql-admin`) is the server's
Entra-only admin. A Bicep deployment script runs as that identity and creates
the contained database users automatically:
- the API app managed identity — `db_datareader` + `db_datawriter`;
- the API staging-slot managed identity — `db_datareader` + `db_datawriter`;
- the GitHub deploy service principal — also `db_ddladmin`, for EF migrations.

EF Core migrations read the SQL FQDN/database name from the deployment outputs
and connect as the deploy identity.

## Required Azure Prerequisites
1. Resource group exists.
2. OIDC deployment identity has both **Contributor** and **User Access
   Administrator** at resource group scope. Contributor provisions the
   resources; User Access Administrator is required because the template
   creates role assignments (the Key Vault Secrets User grants to the app
   identities). Owner also works in place of both. No Microsoft Graph /
   directory-read permission is needed — the deploy identity's object id is read
   from its own OIDC token claim.
3. App Service, APIM, and Front Door naming do not conflict in target subscription.
4. The required resource providers are registered. The workflow registers them
   automatically (Microsoft.Sql, Microsoft.Web, Microsoft.KeyVault,
   Microsoft.ManagedIdentity, Microsoft.OperationalInsights, Microsoft.Insights,
   Microsoft.ApiManagement, Microsoft.Cdn, Microsoft.Network), which requires
   the deploy identity to have the `*/register/action` permission at
   subscription scope (covered by subscription-scope Contributor). If the
   identity is only scoped to the resource group, register the providers once
   manually with `az provider register --namespace <ns>`.
5. If DNS drift prevention is enabled (`enableFrontDoorDnsRecords=true`), the
	deployment identity must also have permission to update record sets in the
	DNS zone resource group (for example **DNS Zone Contributor** on the zone).

> Front Door WAF managed rule sets require the **Premium** Front Door tier. With
> the Standard tier (the prod default), the WAF policy uses custom rules only;
> the template omits managed rules automatically unless the SKU is
> `Premium_AzureFrontDoor`.

## Deployment Validation
1. Manually dispatch Deploy Azure Prod from main.
2. Confirm Azure Login succeeds.
3. Confirm Bicep deployment succeeds.
4. Confirm API and web staging smoke tests pass.
5. Confirm slot swaps succeed.
6. Confirm Front Door smoke test passes.

## Post-Deploy Checks
- API app responds on production.
- Web app responds on production.
- Front Door endpoint responds.
- APIM gateway is provisioned and routing API paths.
- Application Insights receives telemetry.

## Common Failures

### Front Door hostname lookup fails
- Verify profile and endpoint names from workflow env values.
- Verify Front Door resources were created successfully by Bicep deployment.

### APIM provisioning takes longer than expected
- Re-run if timeout occurred while APIM finished provisioning.
- Check APIM activity log for long-running operations.

### Slot swap issues
- Validate both staging slots are healthy before swap.
- Check app startup errors and required configuration values.

### Smoke test failures
- Validate DNS and endpoint names from deployment outputs.
- Review App Service and Front Door diagnostics.
