# CI/CD configuration

The workflows in `.github/workflows` implement the Epic 13 quality and release flow.

## Workflows

- `backend-ci.yml` restores, builds, tests, collects coverage, and checks formatting.
- `frontend-ci.yml` runs the frontend checks when the `frontend` directory exists. This keeps `master` green until the frontend branch is merged, while automatically enabling the checks after that merge.
- `security.yml` runs Gitleaks, .NET vulnerability checks, and `npm audit` at high severity or above.
- `container.yml` builds immutable images tagged with the commit SHA and pushes them to ACR only on `master` when ACR variables are configured.
- `deploy-staging.yml` deploys a successful `master` image and runs the EF migration bundle exactly once before deployment.
- `deploy-production.yml` is manually started with an image SHA. Configure the `production` environment with required reviewers to provide the release approval gate. It deploys to a slot, smoke-tests it, and swaps the slot into production.

## Required GitHub configuration

Create `staging` and `production` environments. Add these secrets to each environment:

- `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`
- `AZURE_SQL_CONNECTION_STRING`

Add these environment variables:

- `ACR_LOGIN_SERVER`, `ACR_NAME`, `AZURE_RESOURCE_GROUP`
- `BACKEND_APP_NAME`, `FRONTEND_APP_NAME` (empty until the frontend App Service exists)
- `BACKEND_HEALTH_URL`, `BACKEND_SLOT_HEALTH_URL`, `NEXT_PUBLIC_API_URL`
- `DEPLOY_SLOT` for production (defaults to `staging`)
- `BACKEND_ROLLBACK_IMAGE` for the last known-good backend image

The Azure service principal must use GitHub Actions OIDC federation and have only the permissions required for ACR push, App Service deployment, and the migration database. No Azure client secret is stored in workflow YAML.

Production migrations are deliberately run by one GitHub job before the slot swap. Runtime startup migration is enabled only for local development; production App Service instances do not race to modify the schema.
