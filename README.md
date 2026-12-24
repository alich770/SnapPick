# SnapPick

Pickup Point Parcel Delivery Management System, a web platform where customers send and receive parcels through partner shops, lockers, and pickup points (inspired by Mondial Relay).

## Team

| Part | Owner | Scope |
|---|---|---|
| 1. Project setup and backend API | **Omar Zebiane** | Name, GitHub repo, wireframes, sign-up and log-in for 5 roles (JWT, BCrypt), parcel workflow and status rules, agent / driver / sorting center / admin endpoints, pickup-expiry job, Serilog logging, Swagger, Docker setup |
| 2. Database | **Ali Chaanani** | ER diagram, 15-table PostgreSQL database (entities, relationships, unique keys, migrations), audit fields and audit log, demo data |
| 3. Frontend website | **Peter Abboud** | Public site (home, tracking, pickup points, prices, partners), log-in and sign-up pages, the 5 role dashboards and their screens, styling for desktop and phone |

## Tech stack

| Part | Choice |
|---|---|
| Backend | ASP.NET Core 9 Web API (C#) |
| ORM | Entity Framework Core 9 + Npgsql |
| Database | PostgreSQL 16 (Docker) |
| Logger | Serilog (console + daily files in `backend/SnapPick.API/logs/`) |
| API docs | Swagger (Swashbuckle) at `/swagger` |
| Auth | JWT bearer tokens, BCrypt password hashing, role-based access |
| Frontend | React + Vite + TypeScript, React Router |

## Run it with Docker (easiest)

You only need [Docker Desktop](https://www.docker.com/products/docker-desktop/) running. From the repo root:
```bash
docker compose up -d --build
```

- Website: http://localhost:3000
- API + Swagger: http://localhost:5080/swagger
- Email inbox (Mailpit): http://localhost:8025

The first build takes a few minutes. Stop everything with `docker compose down` (your data is kept), or `docker compose down -v` to wipe the database.

## Run it for development (live reload)

You need: [.NET 9 SDK](https://dotnet.microsoft.com/download), [Node.js 20+](https://nodejs.org), and Docker Desktop.

**1. Start only the database** (from the repo root):
```bash
docker compose up -d db
```

**2. Start the backend** (it creates the tables and demo data on first run):
```bash
cd backend/SnapPick.API
dotnet run --launch-profile http
```

**3. Start the frontend** (in a second terminal):
```bash
cd frontend
npm install
npm run dev
```

Open http://localhost:5173. Code changes show up immediately (backend: restart `dotnet run`).

## Demo accounts

All demo accounts use the password `SnapPick123!` (local demo only; they're created only when `SEED_DEMO_DATA=true`).

| Role | Email |
|---|---|
| Client | client@snappick.test (also lea@snappick.test) |
| Pickup point (agent) | agent@snappick.test (Hamra shop #12), achrafieh@snappick.test, verdun@snappick.test (locker), jounieh@snappick.test, byblos@snappick.test |
| Driver | driver@snappick.test |
| Sorting center | hub@snappick.test |
| Operations manager | ops@snappick.test (log in at `/admin/login`) |
| Admin | admin@snappick.test (log in at `/admin/login`) |

## User roles

- **Client** sends parcels (size, service type, optional insurance, live price), enters the recipient's name, phone and email (the recipient doesn't need an account), prints the PDF label with its QR code, tracks parcels on a map, gets notifications and, as a recipient, the pickup code.
- **Agent** (pickup point: shop, branch or locker) scans labels with the camera or a scanner: receives drop-offs, shelves parcels a driver delivered, and hands parcels over after checking the pickup code. Reports damaged, lost or misrouted parcels.
- **Driver** carries out movements: collection (drop-off point → hub), hub transfer (hub → hub), delivery (hub → pickup point), and return. Records the parcel's condition and notes at every hand-over, or marks a task failed.
- **Sorting center** sees parcels waiting at the hub and assigns tasks to its drivers.
- **Operations manager** watches the whole network: resolves exceptions, follows returns, assigns any driver, manages pickup point capacity, runs reports.
- **Admin** approves accounts, creates staff, manages pickup points, parcel sizes, service pricing and system settings, and reads the audit log and reports.

Agent, driver, and sorting center sign-ups stay **pending** until an admin approves them. Staff have no public sign-up: they log in at `/admin/login`, and admins create staff accounts from Users and approvals → Staff.

## Parcel lifecycle

```
Created → LabelGenerated → DroppedOff → CollectedByDriver → AtSortingHub ⇄ InTransit (hub transfer)
        → OutForDelivery → ArrivedAtPickupPoint → ReadyForPickup → PickedUp
ReadyForPickup → PickupExpired → ReturnToSenderInitiated → InTransit → ReturnedToSender
Any step in the network → Damaged / Lost (reported) → resolved by an operations manager
LabelGenerated → Cancelled (sender cancels before drop-off; paid shipments are refunded)
```

The rules live in one place (state pattern, `SnapPick.BLL/Workflow/ParcelStates.cs`). A background job reminds recipients before the deadline (pickup days per point type are settings: 14 for shops and branches, 7 for lockers), expires overdue parcels, and starts their return.

## QR codes, documents and maps

- The label QR encodes a tracking link (`/track/SP…?c=…`): a phone opens the public tracking page, and the agent's scanner reads the same code.
- PDFs (QuestPDF): **shipping label** (100 × 150 mm, carrier style with QR), **proof of pickup**, **return report**.
- Maps: Leaflet with OpenStreetMap tiles, no API key. Tracking shows drop-off → hub → pickup point and where the parcel is now. Set `MAP_TILES` for a commercial tile provider in production.

## Notifications and email

- **Strategy pattern:** each delivery channel is a strategy implementing `INotificationChannel` (`SnapPick.BLL/Notifications`): `InAppNotificationChannel` (the bell in the portal, for account holders) and `EmailNotificationChannel` (anyone with an email address). `NotificationService` decides *what* to say and *who* hears it, then uses every channel that can reach each person. Adding SMS means adding one class.
- **Email:** senders and recipients get an email at each step (booked, dropped off, arrived, ready, reminder, collected, returned, incidents). Recipients don't need an account: the "ready for pickup" email carries their pickup code. Emails are written to an outbox table with the change that caused them and sent by a background job (retries with back-off), so a mail-server problem never breaks a shipment.
- **Local inbox:** Docker runs [Mailpit](https://mailpit.axllent.org/), which catches every email: open http://localhost:8025. Nothing is delivered for real. For production, set `EMAIL_HOST`, `EMAIL_PORT`, `EMAIL_SECURITY`, `EMAIL_USER`, `EMAIL_PASSWORD` and `EMAIL_FROM` in `.env`.
- **History for people who sign up later:** when someone creates a client account, every parcel already sent to that email is linked to it, so they see those parcels, their tracking history and pickup codes under My shipments.

## Pricing

Price = size base price × service multiplier + weight above 1 kg × per-kg rate + optional insurance (% of declared value, with a minimum). One strategy class per service type (strategy pattern): Express has a minimum price, Economy includes the first 2 kg, Return has no weight charge. Admins edit sizes and rates from the Pricing page.

## Tests

```bash
dotnet test backend/SnapPick.API.Tests
```

27 tests. Integration tests start a real PostgreSQL in Docker (Testcontainers) and drive the API like the website does: booking → QR drop-off → driver collection → hub → delivery → shelving → wrong PIN rejected → pickup with PIN → PDFs and audit trail; cancellation rules; role security; damaged parcel → operations manager return; every report. Unit tests cover pricing strategies, the state machine, and that the label always fits on one page. GitHub Actions runs them on every push (`.github/workflows/ci.yml`).

## Public demo (Cloudflare tunnel) and real email

- `scripts\public.ps1` puts the local site on the internet through a free Cloudflare quick tunnel and prints the https address (it changes each time). QR codes and email links use it automatically. `scripts\public-stop.ps1` takes it offline. Your PC and Docker must stay on.
- `scripts\use-gmail.ps1` asks for a Gmail address and an app password (Google account > Security > 2-Step Verification > App passwords) and switches email from Mailpit to real delivery through Gmail.
- When the site is public, `.env` runs it in Production mode (no demo seeding, no Swagger, private JWT key) and the demo accounts use the private password stored in `.env`, not the one above.

## Production

1. `cp .env.example .env` and fill in `PUBLIC_URL`, `DB_PASSWORD`, `JWT_KEY` (`openssl rand -base64 48`), `ADMIN_EMAIL` and `ADMIN_PASSWORD` (12+ characters). Keep `SEED_DEMO_DATA=false`.
2. `docker compose up -d --build`
3. Put HTTPS in front (e.g. a reverse proxy or load balancer); the API trusts `X-Forwarded-*` from nginx.

With `ASPNETCORE_ENVIRONMENT=Production` the API refuses to start with the demo JWT key, migrations run on start, the first admin is created from `.env`, and `/health` reports database status. nginx adds security headers and a content security policy. Logs: console and `logs/` (Serilog). Log-in and sign-up are rate limited.

## Database

18 tables: `admins` (admins and operations managers), `clients`, `agents`, `sorting_centers`, `drivers`, `parcel_sizes`, `pricing_rules`, `parcels`, `parcel_status_history`, `parcel_codes`, `transfers`, `proof_of_delivery`, `return_requests`, `parcel_exceptions`, `payments`, `notifications`, `system_settings`, `audit_logs`.

Every table has `created_by`, `created_at`, `updated_by`, `updated_at`, filled in automatically (`created_by` = `Role#Id` of whoever made the change). `audit_logs` records the old and new values of important changes by any user (shipments, status, movements, pickups, exceptions, pricing, capacity, settings) and of every staff change. Passwords and pickup codes are never logged.

Change the schema by editing `backend/SnapPick.COMMON/Entities/`, then from the repo root:
```bash
dotnet ef migrations add DescribeYourChange -p backend/SnapPick.DAL -s backend/SnapPick.API
```
The migration is applied automatically the next time the API starts.

## Project layout

```
backend/
  SnapPick.API/     controllers (Auth, Parcels, Agent, Transfers, Exceptions, Operations, Admin, ...), JWT, middleware, Program
  SnapPick.BLL/     business rules: parcel workflow (state pattern), pricing (strategy pattern), capacity,
                    notifications, exceptions, reports, PDF documents (template method), pickup-expiry job
  SnapPick.DAL/     EF Core DbContext (audit fields + audit log), migrations, demo seeder, bootstrap admin
  SnapPick.COMMON/  entities, enums, DTOs, shared interfaces
  SnapPick.API.Tests/ integration and unit tests
frontend/src/
  components/    layout, UI kit, maps (Leaflet), QR camera scanner
  pages/public/  home, tracking with map, pickup points map, prices, partners, log in, sign up
  pages/client/  dashboard, send parcel, shipments, parcel detail (map, PDFs), notifications, payments
  pages/staff/   agent counter (scan), driver jobs, sorting hub dispatch
  pages/admin/   admin and operations manager: approvals, staff, pickup points, exceptions, returns, pricing, settings, reports, audit
docs/
  REQUIREMENTS.md  functional and non-functional requirements
  SCREENS.md       screens per user type, and a demo walkthrough
  wireframes/      dashboard mockups for each role
```
