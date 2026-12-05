# StoreManager API

A professional ASP.NET Core 8 Web API — a store / order management backend with
JWT authentication, role-based authorization, Entity Framework Core and a
layered (clean) architecture. Built as a portfolio sample.

## Architecture

```
StoreManager.sln
├── src/StoreManager.Domain/         # Entities only, no dependencies
│   └── Entities/                    # Product, Category, Customer, Order,
│                                    # OrderItem, User, RefreshToken, AuditLog
│                                    # + OrderStatus/UserRole
├── src/StoreManager.Application/    # Business logic, no EF Core specifics
│   ├── DTOs/                        # Create/Update/Read DTOs (validated)
│   ├── Common/                      # PagedResult<T>, PagedQuery
│   ├── Interfaces/                  # IAppDbContext, IPasswordHasher, IJwtTokenService
│   └── Services/                    # Product/Category/Customer/Order/Auth/Audit
├── src/StoreManager.Infrastructure/ # EF Core, security, seeding
│   ├── Persistence/                 # AppDbContext (+ configuration, indexes,
│   │                               # soft-delete filters, audit interceptor)
│   ├── Persistence/Seed/            # DbSeeder (demo data on first run)
│   └── Security/                    # BCrypt password hashing, JWT creation
├── src/StoreManager.Api/            # HTTP layer only
│   ├── Controllers/                 # Products, Categories, Customers, Orders,
│   │                               # Auth, Audit
│   ├── Middleware/                  # Global exception handling (ProblemDetails),
│   │                               # security headers
│   ├── Program.cs                   # DI, auth + policies, rate limiting, CORS,
│   │                               # Serilog, health checks, API versioning
│   └── appsettings.json             # Connection strings, JWT, CORS, rate limits
└── tests/StoreManager.Tests/        # xUnit: unit + integration tests
```

Rules the code follows:

- Controllers are thin: they only translate HTTP ↔ service calls.
- All business rules live in the Application services (e.g. an order is
  validated, stock is decremented and totals are computed in `OrderService`).
- The Application layer never references Infrastructure: services depend on
  the `IAppDbContext` abstraction, so the data layer can be swapped.
- Errors are uniform: the exception middleware returns RFC 7807
  `ProblemDetails` (404 for missing resources, 400 for business-rule
  violations, 401 for bad credentials, 409 for concurrency conflicts,
  429 when the rate limit is hit).
- Validation is done with data annotations; invalid payloads return 400.

## What's in this build (Batch B — business features)

On top of everything in Batch A:

- **Redis caching (with in-memory fallback)** — product reads are cached
  (list + single, 1 min TTL). If a Redis server is reachable at
  `Redis:ConnectionString` it is used; otherwise the cache silently falls
  back to memory — the API works identically either way. Writes invalidate
  the product cache (including stock changes from orders and inventory
  adjustments, so reads never go stale).
- **Coupons / discounts** — `Coupon` (code, percent or fixed amount,
  minimum order total, expiry, usage limit). `POST /api/coupons/validate`
  checks a code against a subtotal; `POST /api/orders` accepts an optional
  `couponCode` and applies the discount in the same transaction (fixed
  discounts never exceed the subtotal; usage is counted on success).
- **Inventory management** — `GET /api/inventory/low-stock` lists products
  at or below their low-stock threshold; `POST
  /api/inventory/{productId}/adjust` restocks or corrects stock with a
  required reason, recorded as a `StockAdjustment` (audit trail) and
  visible at `GET /api/inventory/{productId}/adjustments`.
- **Advanced product search** — the product list now searches name,
  description *and* SKU, and filters by price range
  (`?minPrice=&maxPrice=`), on top of the existing category filter,
  paging and sorting.
- **Product image upload** — `POST /api/products/{id}/image` accepts a
  JPEG/PNG/WebP/GIF (max 5 MB), stores it under `uploads/product-images/`
  next to the exe and serves it from `/files/product-images/{file}`; the
  product's `ImageUrl` is set automatically.
- **In-app notifications + SignalR** — order creation, status changes and
  payments write a notification for the admins and push it in real time
  over the SignalR hub at `/hubs/notifications` (admins join the `Admins`
  group). `GET /api/notifications`, `GET /api/notifications/unread-count`,
  `POST /api/notifications/{id}/read`, `POST /api/notifications/read-all`.
- **Hangfire background jobs** — nightly maintenance (expired refresh
  tokens, audit rows older than 90 days, expired coupons deactivated)
  runs on a recurring schedule; `POST /api/admin/jobs/run-cleanup`
  (Admin) runs it on demand. Dashboard at `/hangfire` (admin only — open
  it with `?access_token=<jwt>`). In-memory storage: jobs do not survive
  a restart.
- **Email verification + password reset** — `POST
  /api/auth/request-verification`, `POST /api/auth/verify-email`, `POST
  /api/auth/forgot-password`, `POST /api/auth/reset-password`. Email goes
  through a configurable SMTP abstraction (`Email:Smtp` in
  `appsettings.json`); with no SMTP server configured the message is
  logged instead and the token is returned as `DemoToken` so the flow is
  fully demonstrable from Swagger. Tokens are random, SHA-256 hashed in
  the database, single-use, and expire (24 h verification, 1 h reset). A
  password reset revokes all refresh tokens.
- **Payment sandbox + gateway abstraction** — `IPaymentGateway` with a
  sandbox provider (authorize → capture → refund, fake transaction ids
  `sb-auth-/sb-cap-/sb-ref-`). `POST /api/orders/{id}/pay` charges an
  order (status `Paid`, payment `Captured`); `POST
  /api/orders/{id}/refund` (Admin) refunds it (payment `Refunded`, order
  `Cancelled`). `GET /api/orders/{id}/payments` lists the payment
  history. A real gateway (ZarinPal, Stripe, …) implements the same
  interface and is swapped in via configuration.

## What's in this build (Batch A — professional core)

- **Tests** — xUnit unit tests (order totals/stock, auth, pagination) plus
  integration tests with `WebApplicationFactory` (full register → login →
  create product → create order flow, 401/403/400 cases). Run with
  `dotnet test` — 44 tests, all green.
- **Serilog structured logging** — console + rolling file logs in `logs/`
  (`logs/log-YYYYMMDD.txt`). Every request is logged with method, path,
  status code and elapsed time.
- **Refresh tokens** — short-lived access tokens (15 min) + rotating refresh
  tokens (7 days, SHA-256 hashed in the DB). `POST /api/auth/refresh`
  returns a new pair and revokes the old token; `POST /api/auth/revoke`
  invalidates one.
- **Policy-based authorization** — policies `AdminOnly`,
  `CanManageProducts`, `CanManageCategories`, `CanManageCustomers`,
  `CanManageOrders` guard the write endpoints, on top of the Admin/Customer
  roles (roles keep working as before).
- **Rate limiting** — 5 requests/min per IP on `/api/auth/*`, 100/min per IP
  globally (preflight `OPTIONS` exempt). Exceeding it returns 429 with a
  `ProblemDetails` body.
- **Soft delete** — `Product`, `Category` and `Customer` have `IsDeleted` +
  `DeletedAt` and a global query filter hides them. `DELETE` sets the flag;
  `POST /api/{resource}/{id}/restore` (Admin) brings it back. Seeded data
  is unaffected.
- **Audit logging** — every create/update/delete of products, categories,
  customers and orders is recorded (`AuditLog`: entity, action, user email,
  timestamp, old/new values as JSON) via an EF Core save-changes
  interceptor. `GET /api/audit` (Admin, paginated, filterable by entity
  and action).
- **Transactions** — order creation runs inside an explicit database
  transaction: order + order items + stock changes commit together or roll
  back together on any failure.
- **API versioning** — URL-segment versioning. `/api/v1/...` works, and the
  existing unversioned `/api/...` routes keep working (default v1). The
  Swagger document lists the plain `/api/...` routes.
- **Health checks** — `GET /health` (liveness) and `GET /health/ready`
  (checks the database), both returning JSON.
- **Optimistic concurrency** — `Product` and `Order` carry a `RowVersion`
  concurrency token (exposed as base64 in the DTOs). A `PUT` with a stale
  `RowVersion` returns 409 Conflict with a clear message.
- **Indexes** — `Product.CategoryId`, `Order.CustomerId`,
  `Order.OrderDate`, `AuditLog (EntityName, CreatedAt)` (SKU and email
  uniqueness already existed).
- **CORS + security hardening** — CORS origins are configurable in
  `appsettings.json` (`Cors:AllowedOrigins`, default
  `http://localhost:5000` + `http://localhost:3000`). Security-headers
  middleware sends `X-Content-Type-Options: nosniff`,
  `X-Frame-Options: DENY`, `Referrer-Policy`, a restrictive
  `Permissions-Policy`, removes the `Server` header, and enables HSTS in
  Production.
- **Docker** — multi-stage `Dockerfile` (SDK build → ASP.NET runtime) and
  `docker-compose.yml` (api + PostgreSQL 16). The app still defaults to
  SQLite when run without compose.
- **CI/CD** — `.github/workflows/ci.yml`: on push/PR it restores, builds
  and tests with .NET 8, and a publish job produces the win-x64
  self-contained zip as a build artifact. (Runs on every push to `master`.)

## How to run

Requirements: .NET 8 SDK (or use the Windows build below — no .NET needed).

```bash
dotnet run --project src/StoreManager.Api
```

The API listens on **http://localhost:5000** and Swagger UI is at
**http://localhost:5000/swagger**. The OpenAPI definition is at
**http://localhost:5000/swagger/v1/swagger.json**.

### Windows build

The CI workflow builds a self-contained Windows zip on every push
(download it from the Actions tab → the `StoreManager-Windows` artifact).
Or build it yourself:

```bash
dotnet publish src/StoreManager.Api -c Release -r win-x64 --self-contained -o publish-win
```

Unzip the output anywhere on Windows and double-click `StoreManager.Api.exe`. A console window opens;
then open http://localhost:5000/swagger in a browser. The database file
`store.db` is created next to the exe on first run and seeded automatically.
Close the console window to stop the API.

### Run the tests

```bash
dotnet test
```

44 tests (unit + integration), all passing. Integration tests run against a
throwaway SQLite file, so they never touch your real `store.db`.

### Run with Docker

```bash
docker compose up --build
```

The api runs on http://localhost:5000 backed by PostgreSQL 16 (the compose
file switches the provider with environment variables — no code change).
Stop with `docker compose down` (add `-v` to wipe the database volume).

## Demo accounts (seeded on first run)

| Email | Password | Role |
|---|---|---|
| admin@storemanager.local | Admin123! | Admin |
| user@storemanager.local | User123! | Customer |

## Endpoints

Base URL: `http://localhost:5000`. Every route below also works as
`/api/v1/...` (e.g. `/api/v1/products`).

| Method | Endpoint | Auth | Description |
|---|---|---|---|
| POST | `/api/auth/register` | — | Register (Customer role), returns JWT + refresh token |
| POST | `/api/auth/login` | — | Login, returns JWT (15 min) + refresh token (7 days) |
| POST | `/api/auth/refresh` | — | Exchange a refresh token for a new token pair (rotates) |
| POST | `/api/auth/revoke` | — | Revoke a refresh token |
| GET | `/api/products?page=1&pageSize=20&search=&categoryId=&sortBy=price&sortDir=desc` | Any user | List products (paged, search, filter, sort) |
| GET | `/api/products/{id}` | Any user | One product |
| POST | `/api/products` | Admin | Create product |
| PUT | `/api/products/{id}` | Admin | Update product (send `rowVersion`; stale → 409) |
| DELETE | `/api/products/{id}` | Admin | Soft-delete product |
| POST | `/api/products/{id}/restore` | Admin | Restore a soft-deleted product |
| GET | `/api/categories` | Any user | List categories (paged, search) |
| GET | `/api/categories/{id}` | Any user | One category |
| POST | `/api/categories` | Admin | Create category |
| PUT | `/api/categories/{id}` | Admin | Update category |
| DELETE | `/api/categories/{id}` | Admin | Soft-delete category (blocked if it has products) |
| POST | `/api/categories/{id}/restore` | Admin | Restore a soft-deleted category |
| GET | `/api/customers` | Any user | List customers (paged, search) |
| GET | `/api/customers/{id}` | Any user | One customer |
| POST | `/api/customers` | Admin | Create customer |
| PUT | `/api/customers/{id}` | Admin | Update customer |
| DELETE | `/api/customers/{id}` | Admin | Soft-delete customer |
| POST | `/api/customers/{id}/restore` | Admin | Restore a soft-deleted customer |
| GET | `/api/orders?customerId=&status=` | Any user | List orders (paged, filtered) |
| GET | `/api/orders/{id}` | Any user | One order with items |
| POST | `/api/orders` | Admin | Create order (validates stock, decrements it; optional `couponCode`) |
| PUT | `/api/orders/{id}/status` | Admin | Change order status (send `rowVersion`; stale → 409) |
| DELETE | `/api/orders/{id}` | Admin | Delete order (restores stock) |
| POST | `/api/orders/{id}/pay` | Any user | Charge the order via the payment gateway (sandbox) → Paid |
| POST | `/api/orders/{id}/refund` | Admin | Refund a captured payment → order Cancelled |
| GET | `/api/orders/{id}/payments` | Any user | Payment history for one order |
| GET | `/api/audit?entityName=&action=` | Admin | Audit log (paged) |
| GET | `/api/coupons` | Admin | List coupons (paged, search) |
| GET | `/api/coupons/{id}` | Admin | One coupon |
| POST | `/api/coupons` | Admin | Create coupon (percent or fixed amount) |
| PUT | `/api/coupons/{id}` | Admin | Update coupon |
| DELETE | `/api/coupons/{id}` | Admin | Delete coupon |
| POST | `/api/coupons/validate` | Any user | Check a code against a subtotal (no charge) |
| GET | `/api/inventory/low-stock` | Admin | Products at/below their low-stock threshold |
| POST | `/api/inventory/{productId}/adjust` | Admin | Adjust stock (+restock / −correction) with a reason |
| GET | `/api/inventory/{productId}/adjustments` | Admin | Stock-adjustment history for a product |
| GET | `/api/notifications` | Any user | Your notifications (admins also see broadcasts) |
| GET | `/api/notifications/unread-count` | Any user | Number of unread notifications |
| POST | `/api/notifications/{id}/read` | Any user | Mark one notification read |
| POST | `/api/notifications/read-all` | Any user | Mark all notifications read |
| POST | `/api/auth/request-verification` | Any user | Send a verification email to your address |
| POST | `/api/auth/verify-email` | — | Confirm an email with the verification token |
| POST | `/api/auth/forgot-password` | — | Request a password-reset email |
| POST | `/api/auth/reset-password` | — | Reset the password with the reset token |
| POST | `/api/admin/jobs/run-cleanup` | Admin | Run the Hangfire maintenance job now |
| POST | `/api/products/{id}/image` | Admin | Upload a product image (JPEG/PNG/WebP/GIF, ≤ 5 MB) |
| GET | `/health` | — | Liveness: `{"status":"Healthy"}` |
| GET | `/health/ready` | — | Readiness: checks the database |

Authorization: send `Authorization: Bearer <token>` (use the **Authorize** button
in Swagger UI). Writes require the **Admin** role — a Customer token gets 403.
No token at all gets 401.

### Order rules

- Every item's product must exist and have enough stock, otherwise the whole
  order is rejected with 400 and a clear message (nothing is half-saved).
- Line totals (`quantity × unit price`) and the order total are computed
  server-side; stock is decremented when the order is created and restored
  when the order is deleted.
- Order creation is wrapped in a database transaction, so the order, its
  items and the stock changes are atomic.
- Order status flow: `Pending → Paid → Shipped` (or `Cancelled`).
- Coupons: a percent discount is a percentage of the subtotal; a fixed
  discount never exceeds the subtotal. Expired, inactive, exhausted or
  below-minimum coupons are rejected with a clear message.
- Payments: an order is charged with authorize + capture (sandbox). A
  refund is only possible on a captured payment and cancels the order.

## Configuration (appsettings.json)

| Section | What it does |
|---|---|
| `Redis:ConnectionString` / `Redis:Enabled` | Redis server for the cache. With no server reachable the cache falls back to memory automatically. |
| `Files:ProductImagesPath` / `Files:MaxImageSizeMb` | Where product images are stored (default `uploads/product-images/` next to the exe) and the upload size cap (default 5 MB). |
| `Email:Smtp` | SMTP server for verification/reset emails. Leave `Host` empty (default) and emails are only logged; set a real server to send for real. |
| `Hangfire:AuditRetentionDays` | How long audit rows are kept by the nightly cleanup (default 90). |

## Switching to PostgreSQL

The default database is SQLite (zero setup). The provider is chosen by
configuration — no code change needed:

```bash
Database__Provider=Postgres \
ConnectionStrings__Postgres='Host=localhost;Port=5432;Database=storemanager;Username=postgres;Password=postgres' \
dotnet run --project src/StoreManager.Api
```

(or set `Database:Provider` / `ConnectionStrings:Postgres` in
`appsettings.json`). The Npgsql provider is already referenced; the same
migrations-free `EnsureCreated` + seeding path runs on both providers.
`docker-compose.yml` uses exactly this switch.

## Demo flow (for a live walkthrough)

1. Run the exe (or `dotnet run`), open http://localhost:5000/swagger.
2. `POST /api/auth/login` as `admin@storemanager.local` / `Admin123!`,
   copy the token, click **Authorize** and paste `Bearer <token>`. (The
   login response also contains a `refreshToken` — `POST /api/auth/refresh`
   swaps it for a fresh pair without logging in again.)
3. `GET /api/products` — 12 seeded products; try `?search=headphones`
   and `?sortBy=price&sortDir=desc`. `GET /api/v1/products` returns the
   same list (versioned route).
4. `POST /api/products` — create a product (note the 201 + `Location`).
5. `POST /api/orders` with that product, quantity 3 — note the computed
   `totalAmount`.
6. `GET /api/products/{id}` — stock dropped by 3.
7. `POST /api/orders` with quantity 999 — rejected with 400 and a clear
   "Insufficient stock" message.
8. `DELETE /api/products/{id}` then `GET /api/products` — the product is
   gone; `POST /api/products/{id}/restore` brings it back.
9. `GET /api/audit` — every change above is listed with who did it and when.
10. Remove the token (or use the Customer account) and retry a POST — 401/403.
11. `GET /health` and `GET /health/ready` — both `Healthy`.

### Batch B demo steps (continue from above)

12. Coupons: `POST /api/coupons` — create `WELCOME10` (Percent, 10).
    `POST /api/coupons/validate` with subtotal 100 → discount 10.
    `POST /api/orders` with `couponCode: "WELCOME10"` — note
    `discountAmount` and the reduced `totalAmount`.
13. Inventory: `GET /api/inventory/low-stock` — the Espresso Machine
    (stock 8) is listed. `POST /api/inventory/{id}/adjust` with
    `quantityChange: 5, reason: "Weekly restock"` — stock becomes 13 and
    the adjustment is listed at `GET /api/inventory/{id}/adjustments`.
14. Search: `GET /api/products?search=Bluetooth` finds the headphones by
    description; `GET /api/products?minPrice=300&maxPrice=400` finds only
    the 4K monitor.
15. Image: `POST /api/products/{id}/image` with a PNG file — the response
    has `imageUrl`; open `/files/product-images/{file}` in a browser.
16. Payments: `POST /api/orders/{id}/pay` — order becomes `Paid`,
    payment `Captured` (sandbox txn `sb-cap-...`). `GET
    /api/orders/{id}/payments` shows the history. `POST
    /api/orders/{id}/refund` — payment `Refunded`, order `Cancelled`.
17. Notifications: `GET /api/notifications` — the orders and the payment
    above each created an admin notification. Connect a SignalR client to
    `/hubs/notifications?access_token=<jwt>` and create an order to see
    it arrive live.
18. Email: `POST /api/auth/forgot-password` with a registered email —
    no SMTP is configured, so the token comes back as `DemoToken` (and is
    logged). `POST /api/auth/reset-password` with that token + a new
    password, then log in with the new password.
19. Hangfire: `POST /api/admin/jobs/run-cleanup` — the maintenance job
    runs now. Open `/hangfire?access_token=<jwt>` in a browser for the
    dashboard (admin only).

## Seed data

3 categories (Electronics, Home & Kitchen, Sports & Outdoors), 12 realistic
products, 2 customers, 1 sample order (Paid), and the two demo accounts above.
Seeding runs only when the database is empty.

## Launch-directory independence (fixed 2026-12-05)

The exe finds everything next to itself, no matter where it is launched from
(double-click, terminal, shortcut, Wine):

- The SQLite file is resolved against `AppContext.BaseDirectory`, so
  `store.db` is always created beside the exe.
- The content root is `AppContext.BaseDirectory`, so `appsettings.json` is
  always found beside the exe (a missing `Jwt:Key` now fails fast at
  startup with a clear message instead of a 500 on the first request).

Both were real bugs caught by a fresh-directory launch test: the first
Batch A build crashed on a fresh start when launched from another folder
(`no such table: Users`) and then 500'd every request (`Jwt:Key` null).
