# CI/CD configuration

The workflows in `.github/workflows` implement the Epic 13 quality and release flow.

## Workflows

- `backend-ci.yml` restores, builds, tests, collects coverage, and checks formatting.
- `frontend-ci.yml` runs the frontend checks when the `frontend` directory exists. This keeps `master` green until the frontend branch is merged, while automatically enabling the checks after that merge.
- `security.yml` runs Gitleaks, .NET vulnerability checks, and `npm audit` at high severity or above.
- `container.yml` builds immutable images tagged with the commit SHA and pushes them to Google Artifact Registry only on `master` when GCP variables are configured.
- `deploy-production.yml` deploys a successful `master` image to the single `production` environment, or can be started manually with an image SHA. It runs the PostgreSQL migration bundle against Neon exactly once, deploys new Cloud Run revisions, and verifies health.
- `rollback-production.yml` manually routes production traffic to a specified known-good Cloud Run revision.

## Required GitHub configuration

This project uses one GitHub Environment named `production`. The Neon connection string is read from Google Secret Manager during the migration job, so it is not duplicated in GitHub Secrets.

Add these environment variables:

- `GCP_PROJECT_ID`, `GCP_REGION`, `GCP_ARTIFACT_REGISTRY` (repository name, for example `resume-images`)
- `GCP_WORKLOAD_IDENTITY_PROVIDER`, `GCP_DEPLOY_SERVICE_ACCOUNT`
- `GCP_RUNTIME_SERVICE_ACCOUNT`
- `GCP_BACKEND_SERVICE`, `GCP_FRONTEND_SERVICE` (empty until the frontend service exists)
- `NEON_DATABASE_SECRET_NAME` if the Cloud Run service reads the database string from Secret Manager
- `NEXT_PUBLIC_API_URL`

The Google service account must be bound to GitHub Actions through Workload Identity Federation and have only the permissions required for Artifact Registry push and Cloud Run deployment. No service-account key is stored in workflow YAML.

Production migrations are deliberately run by one GitHub job before the Cloud Run release. Runtime startup migration is enabled only for local development; production Cloud Run instances do not race to modify the schema.

`GCP_ARTIFACT_REGISTRY` is the Artifact Registry repository name. The workflows build the full image prefix, for example:

```text
europe-west1-docker.pkg.dev/my-project/resume-images
```

The Cloud Run runtime service account must also be allowed to pull images from this Artifact Registry repository and access the required Secret Manager secrets and Cloud Storage bucket.

The workflows combine `GCP_REGION`, `GCP_PROJECT_ID` and `GCP_ARTIFACT_REGISTRY` into the full image prefix and configure Docker authentication for the regional Artifact Registry host automatically. After deployment, the production workflow resolves the backend URL with `gcloud run services describe` and checks `/health/live` and `/health/ready`; no health URL variable is required.

The Neon secret may be stored either as the URI copied from Neon (`postgresql://...`) or as an ADO.NET/Npgsql connection string (`Host=...;Port=...`). The migration workflow and backend normalize the URI form automatically.
