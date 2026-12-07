# CI/CD configuration

The workflows in `.github/workflows` implement the Epic 13 quality and release flow.

## Workflows

- `backend-ci.yml` restores, builds, tests, collects coverage, and checks formatting.
- `frontend-ci.yml` runs the frontend checks when the `frontend` directory exists. This keeps `master` green until the frontend branch is merged, while automatically enabling the checks after that merge.
- `security.yml` runs Gitleaks, .NET vulnerability checks, and `npm audit` at high severity or above.
- `container.yml` builds immutable images tagged with the commit SHA and pushes them to Google Artifact Registry only on `master` when GCP variables are configured.
- `deploy-staging.yml` deploys a successful `master` image to Cloud Run and runs the PostgreSQL migration bundle against Neon exactly once before deployment.
- `deploy-production.yml` is manually started with an image SHA. Configure the `production` environment with required reviewers to provide the release approval gate. It deploys new Cloud Run revisions and verifies health before completing the release.
- `rollback-production.yml` manually routes production traffic to a specified known-good Cloud Run revision.

## Required GitHub configuration

Create `staging` and `production` environments. Add this secret to each environment:

- `NEON_DATABASE_URL`

Add these environment variables:

- `GCP_PROJECT_ID`, `GCP_REGION`, `GCP_ARTIFACT_REGISTRY`
- `GCP_WORKLOAD_IDENTITY_PROVIDER`, `GCP_DEPLOY_SERVICE_ACCOUNT`
- `NEON_DATABASE_SECRET_NAME`
- `BACKEND_SERVICE_NAME`, `FRONTEND_SERVICE_NAME` (empty until the frontend service exists)
- `BACKEND_HEALTH_URL`, `NEXT_PUBLIC_API_URL`

The Google service account must be bound to GitHub Actions through Workload Identity Federation and have only the permissions required for Artifact Registry push and Cloud Run deployment. No service-account key is stored in workflow YAML.

Production migrations are deliberately run by one GitHub job before the Cloud Run release. Runtime startup migration is enabled only for local development; production Cloud Run instances do not race to modify the schema.

`GCP_ARTIFACT_REGISTRY` must be the full image prefix, for example:

```text
europe-central2-docker.pkg.dev/my-project/resume
```

The Cloud Run runtime service account must also be allowed to pull images from this Artifact Registry repository and access the required Secret Manager secrets and Cloud Storage bucket.

The full `GCP_ARTIFACT_REGISTRY` prefix is used by the workflows, while its host is extracted automatically for Docker authentication.
