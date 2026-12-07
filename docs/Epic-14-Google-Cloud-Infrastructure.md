# [EPIC-14] Інфраструктура та деплой (Google Cloud + Neon)

## Мета

Розгорнути Resume Builder у Google Cloud у спосіб, придатний для навчального та staging-середовища, з автоматичним CI/CD, безпечним зберіганням секретів, контрольованими міграціями бази даних і можливістю rollback.

У цьому варіанті Google Cloud використовується для виконання застосунку, контейнерів, файлів, секретів і моніторингу. PostgreSQL база даних розміщується в Neon.

## Цільова архітектура

```text
GitHub Actions
    |
    +--> Artifact Registry
    |       +--> resume-backend:<git-sha>
    |       +--> resume-frontend:<git-sha>
    |
    +--> Cloud Run: resume-backend
    +--> Cloud Run: resume-frontend
    +--> Cloud Run Job: database migrations

Cloud Run backend
    +--> Neon PostgreSQL
    +--> Cloud Storage
    +--> Secret Manager
    +--> Pub/Sub or Cloud Tasks
    +--> Cloud Logging and Monitoring
```

## Відповідність сервісів

| Функція | Google Cloud / зовнішній сервіс |
|---|---|
| Backend API | Cloud Run service |
| Next.js SSR frontend | Cloud Run service |
| Docker registry | Artifact Registry |
| Реляційна база | Neon PostgreSQL |
| Файли та зображення | Cloud Storage |
| Секрети | Secret Manager |
| Фонові задачі | Cloud Tasks для HTTP jobs або Pub/Sub для event-driven jobs |
| Логи | Cloud Logging |
| Метрики та alerts | Cloud Monitoring |
| CI/CD authentication | GitHub Actions OIDC + Workload Identity Federation |
| TLS і HTTPS | Cloud Run managed URL; custom domain за потреби |

## Середовища

Потрібно створити щонайменше два середовища:

- `staging` — автоматичний деплой після успішного merge у `master`;
- `production` — ручний запуск із required reviewer у GitHub Environment.

Для staging і production використовуються окремі Cloud Run services, Neon branches/projects, secrets і buckets. Production не повинен використовувати staging database або staging storage.

## Google Cloud ресурси

Створити та налаштувати:

1. Google Cloud project із підключеним billing account.
2. Artifact Registry repository для Docker images.
3. Cloud Run service для backend.
4. Cloud Run service для frontend.
5. Cloud Run Job для одноразового запуску EF migrations.
6. Cloud Storage bucket для user uploads та export files.
7. Secret Manager secrets.
8. Service accounts із мінімальними IAM permissions.
9. Cloud Logging, Monitoring dashboards і alert policies.

Регіон для всіх GCP-ресурсів потрібно вибрати однаковий, якщо це можливо. Neon branch слід обрати в найближчому доступному регіоні для зменшення затримки.

## База даних Neon PostgreSQL

Поточний backend використовує SQL Server, тому перед підключенням Neon потрібно виконати provider migration:

- замінити `Microsoft.EntityFrameworkCore.SqlServer` на `Npgsql.EntityFrameworkCore.PostgreSQL`;
- замінити `UseSqlServer` на `UseNpgsql`;
- перевірити SQL Server-specific types, functions та indexes;
- створити нову initial PostgreSQL migration;
- видалити залежність від старих SQL Server migrations;
- запускати migrations окремим Cloud Run Job або окремим GitHub Actions job.

Production data migration не потрібна, оскільки в базі немає важливих користувацьких даних. Тестові дані можна не переносити.

Connection string не зберігається в репозиторії. Вона передається backend через Secret Manager або Cloud Run secret reference.

## Jira User Stories

### [US1E14] Cloud Run для backend API

**Як DevOps**, я хочу розгорнути стабільний HTTPS API та webhooks у Cloud Run, щоб backend був доступний після restart і scale-out.

**Technical details:** окремий Cloud Run service, image з Artifact Registry, порт `8080`, `min-instances=0`, контрольований `max-instances`, service account без зайвих прав.

**Acceptance criteria:**

1. Backend deploy-иться за immutable Git SHA image і працює лише через HTTPS.
2. `health/live` не перевіряє зовнішні залежності, а `health/ready` перевіряє Neon із timeout.
3. Telegram, Stripe і OAuth callback URLs використовують стабільний backend URL.
4. Після restart або scale-out jobs і дані не втрачаються через локальну файлову систему контейнера.

### [US2E14] Cloud Run для Next.js frontend

**Як DevOps**, я хочу розгорнути Node SSR frontend у Cloud Run, щоб Next.js pages та live editor працювали у staging і production.

**Technical details:** окремий Cloud Run service, Node runtime у контейнері, `NEXT_PUBLIC_API_URL` як environment configuration, не static-only deployment.

**Acceptance criteria:**

1. Next.js version сумісна з Node runtime і збирається у CI.
2. SSR, auth navigation і static assets працюють після deploy.
3. Public routes доступні, а private pages не кешуються як public content.
4. Frontend і backend можуть масштабуватися незалежно.

### [US3E14] Neon PostgreSQL

**Як DevOps/DBA**, я хочу розмістити реляційну базу у Neon, щоб зберігати дані resume та accounts без керування VM.

**Acceptance criteria:**

1. Backend використовує Npgsql, а PostgreSQL migrations проходять у чистому Neon project.
2. Staging і production мають ізольовані Neon branches/projects.
3. Migrations запускаються один раз окремим job до application deployment.
4. Connection string не зберігається у Git або Docker image.
5. Тестується створення, читання, оновлення і видалення ключових сутностей.

### [US4E14] Cloud Storage

**Як DevOps**, я хочу зберігати templates, photos, exports та media поза локальним диском контейнера.

**Acceptance criteria:**

1. Bucket private, має uniform bucket-level access і доступний лише backend service account.
2. Upload/read/delete працюють через storage adapter.
3. Public previews та signed URLs видаються лише після ownership/access check.
4. Lifecycle policy видаляє тимчасові exports після погодженого retention period.

### [US5E14] Secret Manager і IAM

**Як DevOps**, я хочу централізовано керувати секретами, щоб credentials не потрапляли у код, image або логи.

**Acceptance criteria:**

1. JWT key, Stripe keys, Telegram token, OAuth credentials і Neon URL зберігаються у Secret Manager.
2. Cloud Run runtime service account має лише потрібні read permissions.
3. GitHub Actions використовує OIDC Workload Identity Federation без довгоживучого JSON key.
4. У logs відсутні secret values, tokens, authorization headers і connection strings.

### [US6E14] Cloud Tasks / Pub/Sub

**Як DevOps/розробник**, я хочу мати durable background processing, щоб переживати restart і retry delivery.

**Acceptance criteria:**

1. Message має job/correlation ID і не містить зайвих персональних даних.
2. Worker ідемпотентний, має bounded retries, timeout і dead-letter handling.
3. Duplicate delivery не створює повторний export або deletion result.
4. Integration test перевіряє restart worker, повторну доставку та failed/dead-letter сценарій.

### [US7E14] Google Cloud observability

**Як DevOps**, я хочу бачити логи, traces і performance metrics, щоб локалізувати проблеми до масового впливу.

**Acceptance criteria:**

1. Correlation ID проходить через frontend, API, Neon і worker.
2. Вимірюються HTTP latency/error rate, queue lag, dependency failures і Cloud Run revision errors.
3. Traces та logs не містять PII, auth headers, OTP або secret query parameters.
4. Synthetic check і exception alert дають actionable context.

### [US8E14] Health checks і auto-healing

**Як DevOps**, я хочу автоматично виявляти unhealthy revisions і повертати трафік до здорової revision.

**Acceptance criteria:**

1. `/health/live` і `/health/ready` доступні для Cloud Run health verification.
2. Readiness failure не вважається liveness failure; app не перезапускається через тимчасову недоступність Neon.
3. Synthetic probe перевіряє відомий public route і очікуваний HTTP response.
4. Production deployment використовує revision traffic split або rollback до попередньої revision.

### [US9E14] Network і application security

**Як DevOps/security**, я хочу обмежити доступ до внутрішніх ресурсів і публічних endpoint-ів.

**Acceptance criteria:**

1. Backend, storage та secrets не мають зайвих public permissions.
2. CORS, CSRF, rate limiting, Stripe signature validation і OAuth state validation налаштовані.
3. Public webhooks мають HTTPS, signature validation і захист від replay.
4. Security scan і авторизований ZAP baseline не знаходять blocking vulnerabilities на staging.

### [US10E14] Monitoring і alerting

**Як DevOps**, я хочу отримувати actionable alerts, щоб швидко реагувати на деградацію або збій.

**Acceptance criteria:**

1. Alerts налаштовані для 5xx, latency, health availability, failed jobs, Neon connectivity і dependency errors.
2. Alerts маршрутизуються до погодженого каналу та не містять персональних даних.
3. Є suppression для планових deployment tests і severity routing.
4. Staging alert drill підтверджує доставку alert та посилання на runbook.

### [US11E14] Disaster recovery і backup policy

**Як DevOps/DBA**, я хочу мати перевірений процес відновлення, щоб мінімізувати втрату даних після аварії.

**Acceptance criteria:**

1. Для Neon визначені retention, restore procedure, RPO/RTO та відповідальний owner.
2. Restore drill виконується у нову ізольовану Neon branch/project без перезапису production.
3. Після restore перевіряються users, resumes, files, secrets і worker jobs.
4. Документуються фактичні restore time, gaps і кроки rollback.

## Контейнери

Кожен image має отримувати immutable tag за SHA коміту:

```text
REGION-docker.pkg.dev/PROJECT_ID/resume/resume-backend:GIT_SHA
REGION-docker.pkg.dev/PROJECT_ID/resume/resume-frontend:GIT_SHA
```

Не використовувати `latest` для staging або production deployment.

Backend і frontend мають слухати порт `8080`, передавати health endpoints і працювати без root privileges.

## CI/CD

### Pull Request

Pipeline повинен виконувати:

- restore та Release build backend;
- backend tests і coverage;
- перевірку форматування змінених C# файлів;
- `npm ci`, lint, TypeScript check і Next.js build;
- Storybook build;
- Vitest/Playwright tests;
- Docker build без push;
- dependency audit та secret scan.

### Merge у master

Pipeline повинен:

1. Зібрати backend і frontend images.
2. Додати Git SHA tags.
3. Push images до Artifact Registry.
4. Запустити database migration job один раз.
5. Deploy нові revisions у staging Cloud Run.
6. Виконати smoke tests.

### Production release

Production deploy запускається вручну для конкретного image SHA:

1. Перевірити, що image існує в Artifact Registry.
2. Запустити migrations один раз.
3. Deploy нову Cloud Run revision без негайного перемикання всього трафіку.
4. Перевірити health і smoke endpoints.
5. Отримати approval через GitHub Environment.
6. Перенаправити traffic на нову revision.
7. Зберегти попередню revision для rollback.

## Authentication і secrets

GitHub Actions авторизується в Google Cloud через Workload Identity Federation. Service account keys у GitHub Secrets не зберігаються.

Мінімальний набір secrets/configuration:

```text
GCP_PROJECT_ID
GCP_PROJECT_NUMBER
GCP_REGION
GCP_WORKLOAD_IDENTITY_PROVIDER
GCP_DEPLOY_SERVICE_ACCOUNT
NEON_DATABASE_URL
NEXT_PUBLIC_API_URL
```

Stripe, Telegram, JWT та інші application secrets зберігати в Secret Manager і передавати в Cloud Run як secret references.

## Storage

User uploads, images і generated files зберігаються в Cloud Storage. Bucket має:

- uniform bucket-level access;
- block public access;
- окремі staging і production buckets;
- lifecycle policy для тимчасових export files;
- IAM доступ лише для backend service account.

Публічні файли видаються через контрольований application endpoint або signed URLs, а не через відкритий bucket.

## Background jobs

Для коротких HTTP-завдань використовувати Cloud Tasks. Для подій і fan-out processing використовувати Pub/Sub.

Worker не повинен запускати необмежену кількість паралельних jobs. Для кожної задачі потрібні:

- idempotency key;
- retry policy;
- dead-letter handling;
- structured logging;
- обмеження часу виконання.

## Health checks і observability

Backend повинен мати:

- `GET /health/live` — процес працює;
- `GET /health/ready` — backend має доступ до Neon та критичних залежностей.

У Cloud Logging додати structured logs без паролів, токенів і персональних секретів. У Cloud Monitoring налаштувати alerts для:

- HTTP 5xx;
- високої latency;
- Cloud Run container crashes;
- failed jobs;
- database connection failures;
- перевищення бюджету або usage thresholds.

## Security requirements

- GitHub Actions має лише необхідні IAM permissions.
- Production deployment доступний лише через protected environment.
- Containers запускаються non-root.
- Secrets не потрапляють у Git, Docker layers або логи.
- Artifact Registry images перевіряються security scan.
- Cloud Storage bucket не є публічним за замовчуванням.
- Neon connection string передається через Secret Manager.
- Для Cloud Run встановити authentication policy відповідно до ролі endpoint: public для frontend/public API, IAM або application auth для internal endpoints.

## Acceptance criteria

- [ ] Backend запускається як Cloud Run service.
- [ ] Frontend запускається як окремий Cloud Run service.
- [ ] Images зберігаються в Artifact Registry і тегуються Git SHA.
- [ ] Backend працює з Neon PostgreSQL.
- [ ] PostgreSQL migrations створюються та виконуються успішно.
- [ ] Migrations запускаються окремим одноразовим job, а не на кожному Cloud Run instance.
- [ ] Uploads і generated files зберігаються у Cloud Storage.
- [ ] Secrets зберігаються в Secret Manager.
- [ ] GitHub Actions використовує OIDC/Workload Identity Federation.
- [ ] PR pipeline блокує merge при failed tests, build, security scan або high/critical dependency vulnerability.
- [ ] Merge у `master` автоматично деплоїть staging.
- [ ] Production deploy потребує manual approval.
- [ ] Production rollback до попередньої Cloud Run revision перевірений.
- [ ] `/health/live` і `/health/ready` доступні після deploy.
- [ ] Logs і alerts налаштовані.
- [ ] Налаштовані billing budget alerts і cleanup старих images.

## Обмеження та витрати

Для навчального low-traffic середовища планується використовувати free tiers Cloud Run, Artifact Registry, Secret Manager і Neon. Безкоштовність не гарантується при перевищенні лімітів, тому потрібно встановити budget alerts, `min-instances=0`, обмежити `max-instances` і видаляти старі images.

## Поза межами цього Epic

- міграція production-користувацьких даних;
- high-availability multi-region deployment;
- Kubernetes/GKE;
- custom domain і CDN, якщо вони не потрібні для поточного навчального релізу;
- платні Neon або Google Cloud плани.

## Офіційні посилання

- [Cloud Run documentation](https://cloud.google.com/run/docs)
- [Artifact Registry pricing and storage](https://cloud.google.com/artifact-registry/pricing)
- [Cloud Run pricing and free tier](https://cloud.google.com/run/pricing)
- [Google Cloud Workload Identity Federation for deployment pipelines](https://cloud.google.com/iam/docs/workload-identity-federation-with-deployment-pipelines)
- [Neon pricing and free plan](https://neon.com/pricing)
