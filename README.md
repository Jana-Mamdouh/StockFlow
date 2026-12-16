# StockFlow — Inventory & Order Management

**A full-stack inventory and order reservation workspace** built with ASP.NET Core 8, Angular 19 and SQL Server. StockFlow tracks available and reserved units, prevents overselling under concurrent order requests, and records inventory changes with an auditable movement ledger.

![StockFlow dashboard — actual Angular demo UI](docs/dashboard.png)

> Screenshots are captured from the running Angular application in **demo mode**. All demo data is fictional; it uses browser-local persistence, not SQL Server. The Docker configuration runs the real API and database.

## Highlights

- **Overview:** server-derived inventory totals, order counts, seven-day activity and status charts, recent orders and stock alerts.
- **Inventory:** paginated product catalog, search by name/SKU, stock filters, product creation and receipt.
- **Orders:** paginated search by order ID or product, status filters, stock reservation, confirmation and cancellation.
- **Stock ledger:** an administrator-only, paginated movement history with product and movement filters.
- **Low stock:** separate zero-stock and 1–5-unit worklists, with restocking actions for admins.
- **Responsive Angular:** standalone components, signals, typed HTTP services, reactive UI, forms, authentication interceptor, keyboard-visible focus and mobile navigation.
- **Backend:** EF Core rowversion concurrency, transactionally recorded order changes, idempotency keys, timed reservations, JWT authentication, admin/sales authorization, and a background outbox for low-stock notifications.

## Screenshots

| Inventory catalog | Order management |
| --- | --- |
| ![Inventory](docs/inventory.png) | ![Orders](docs/orders.png) |

| Stock ledger | Low stock alerts |
| --- | --- |
| ![Stock history](docs/history.png) | ![Alerts](docs/alerts.png) |

<details>
<summary>Mobile overview</summary>

![Mobile view](docs/mobile.png)

</details>

## Architecture

```mermaid
flowchart LR
    UI["Angular 19 workspace"] -->|HTTPS / JSON + JWT| API["ASP.NET Core 8 API"]
    API --> SERVICE["Infrastructure / OrderService"]
    SERVICE --> DOMAIN["Domain entities / stock invariants"]
    API --> EF["EF Core AppDb"]
    SERVICE --> EF
    EF --> DB[("SQL Server")]
    EXP["Expiry BackgroundService"] --> SERVICE
    OUT["Outbox BackgroundService"] --> EF
    OUT --> SMTP["Mailpit / SMTP"]
    DEMO["Static demo mode"] --> LOCAL[("Browser localStorage")]
    UI -. demo only .-> DEMO
```

The project uses a layered architecture: the Domain contains business rules and has no database dependency; Infrastructure provides EF Core persistence and order orchestration; the API owns transport, authentication and hosted workers. The UI uses a typed service that selects either the API or a separate local demo adapter.

| Layer | Responsibilities |
| --- | --- |
| `StockFlow.Domain` | Product and order invariants, entities and statuses |
| `StockFlow.Infrastructure` | SQL Server model, migrations, concurrency and order workflow |
| `StockFlow.Api` | Minimal API, JWT, roles, pagination, dashboard, Swagger and workers |
| `web` | Angular workspace, forms, charts, paginated tables and demo adapter |
| `tests` | Domain unit tests and SQL Server integration tests with Testcontainers |

### Order flow

```mermaid
stateDiagram-v2
    [*] --> Pending: reserve available units
    Pending --> Confirmed: confirm before expiry / ship
    Pending --> Cancelled: cancel / release units
    Pending --> Cancelled: worker expires / release units
    Confirmed --> [*]
    Cancelled --> [*]
```

- SQL Server rowversions detect conflicting stock writes. Order creation retries a bounded number of database conflicts, reloading tracked state.
- An idempotency key is unique per user. Retrying the same order returns the existing record; a different payload using the same key is rejected.
- The order, stock reservation, ledger and low-stock outbox entry are saved in a single EF Core transaction.
- The expiry worker checks every minute; the order confirmation rule also checks its expiry time.
- The outbox worker provides **at-least-once**, single-instance email delivery using Mailpit locally. Duplicate delivery is possible after a crash.
- Stock has database check constraints, a unique SKU index and a searchable catalog. The low stock threshold is five available units.

## Quick start: full stack

Requirements: Docker Desktop (with Docker Compose). The SQL Server image is configured for linux/amd64; Apple Silicon users may need x86 emulation. On systems where the database image cannot run, use a reachable SQL Server instance instead.

```bash
cp .env.example .env
# Edit .env: set strong unique passwords and a random JWT key.
docker compose up --build
```

- Application: http://localhost:4200
- Swagger: http://localhost:8080/swagger
- Local mail inbox: http://localhost:8025

Sign in using the admin email/password you set in `.env`. Create products, receive stock, then reserve an order. Register a separate sales account to try the restricted role. The real database starts empty (except the admin). Never commit `.env` or deploy sample credentials.

For local frontend development with the API running:

```bash
cd web
npm ci
npm start
```

The frontend proxies /api to port 8080. The Docker web server also proxies /api to the API service.

## Database migrations

The API calls `MigrateAsync()` on startup. The initial EF Core migration and model snapshot are checked in. For new development databases, the schema is applied automatically. This is not an in-place upgrade of databases initialized by the earlier EnsureCreated version. Back up any existing data and choose a new database/volume, or create a reviewed baseline/data migration before switching an existing database. No automatic destructive reset is performed.

To generate a future migration (requires .NET 8 SDK and EF CLI):

```bash
dotnet tool install --global dotnet-ef --version 8.0.11
dotnet ef migrations add NextChange --project src/StockFlow.Infrastructure --startup-project src/StockFlow.Api
dotnet ef migrations script --idempotent --project src/StockFlow.Infrastructure --startup-project src/StockFlow.Api
```

For applying migrations outside Docker, set `ConnectionStrings__Db` to the target server connection before running `dotnet ef database update` with the same project options.

## API reference

| Endpoint | Access / behavior |
| --- | --- |
| POST /api/auth/register, /login | Public, registration creates Sales accounts |
| GET /api/dashboard | Authenticated; order metrics scoped to user unless Admin |
| GET /api/products | Authenticated; search, stock, page, pageSize |
| POST /api/products | Admin; create product |
| POST /api/products/{id}/receive | Admin; receive inventory |
| GET /api/movements | Admin; productId, reason, page, pageSize |
| GET /api/orders | Authenticated; search, status, page, pageSize; owner-scoped unless Admin |
| POST /api/orders | Authenticated; requires Idempotency-Key header |
| POST /api/orders/{id}/confirm or /cancel | Owner or Admin; enforce order state |

List responses use `{ items, total, page, pageSize }`. Page size is limited to 1–100, and the page number is clamped to the available range. The old per-product movement endpoint remains available for admins.

## Demo and GitHub Pages

The **same Angular UI** can run in a browser-only mode with fictional products, orders, real interactive controls and local persistence. No login or database is needed; click **Explore interactive demo** on the login page. This mode does not call, simulate the security of, or verify the real backend. Reset demo data from the sidebar.

```bash
cd web
npm ci
npm run build:demo
```

This creates `web/dist/browser` for static hosting and a standalone `web/dist/StockFlow-Demo.html` which can be opened in a browser.

To publish on GitHub:
1. Create a public repo named **StockFlow**.
2. Push the **contents** of the StockFlow folder, including the hidden `.github` and `.gitignore`. Do not push node_modules, bin, obj, dist or .env.
3. In repository Settings → Pages choose GitHub Actions.
4. In Actions run **Deploy StockFlow Demo to GitHub Pages**. The workflow builds, smoke-tests and deploys the frontend-only demo.
5. Use the URL reported by the successful deployment in your portfolio. GitHub Pages cannot host the ASP.NET Core API or SQL Server. A full-stack deployment would require API hosting, database hosting and appropriate security configuration.

## Testing

```bash
# Backend unit tests (no database needed)
dotnet test tests/StockFlow.Tests --filter FullyQualifiedName~ProductTests
# All backend tests; requires Docker for Testcontainers / SQL Server
dotnet test tests/StockFlow.Tests

# Frontend build and browser smoke tests
cd web
npm ci
npm run build
npx playwright install chromium
npm run test:demo
```

The SQL Server integration tests cover concurrent reservations, role enforcement, idempotency, search/pagination, dashboard scoping, movement records and order confirmation. The browser smoke test exercises the demo UI including responsive layout. Set `SCREENSHOTS=1` when running that test to refresh the screenshots in `docs/`.

CI is defined in `.github/workflows/ci.yml`. For production deployments, add HTTPS enforcement, issuer/audience validation for JWT, rate limiting, secret management, real SMTP, observability and a multi-instance outbox delivery design. The UI uses USD for the demo currency. This project is a portfolio engineering prototype, not a certified production inventory service.
