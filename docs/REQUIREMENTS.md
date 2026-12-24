# SnapPick: Requirements

Pickup Point Parcel Delivery Management System.
Team: Omar Zebiane (setup and backend API), Ali Chaanani (database), Peter Abboud (frontend).

## 1. Purpose

SnapPick is a web platform where customers send and receive parcels through partner shops, lockers, and pickup points instead of home delivery. It connects five types of users: clients, pickup point agents, drivers, sorting centers, and administrators. It tracks every parcel from booking until it is collected or returned to the sender.

## 2. Users and roles

| Role | Who | Account activation |
|---|---|---|
| Client | Person who sends or receives parcels | Active right after sign-up |
| Agent | Partner shop or locker that receives and hands out parcels | Needs admin approval |
| Driver | Delivery employee who moves parcels between points and the hub | Needs admin approval |
| Sorting center | Hub that sorts parcels and assigns drivers | Needs admin approval |
| Admin | Manages users, pricing, reports, and audit | Created by an existing admin (no public sign-up) |

## 3. Functional requirements

### 3.1 Accounts and access
- FR-1. Visitors can sign up as a client, agent, driver, or sorting center, using a sign-up form specific to that role. Admins log in at a separate address (`/admin/login`) and cannot sign up publicly. New admins are created by an existing admin.
- FR-2. Client accounts are active right away. All other accounts stay pending until an admin approves them.
- FR-3. Users log in with their role, email, and password (admins at `/admin/login`). Pending or blocked accounts cannot log in.
- FR-4. Passwords are stored hashed (BCrypt), never in plain text.
- FR-5. Each role can only reach its own screens and API endpoints (role-based access with JWT tokens).
- FR-6. An email can be used at most once per role. A driver's license number must be unique.

### 3.2 Public website (no login)
- FR-7. Visitors see a home page with Log in and Sign up in the header.
- FR-8. Anyone can track a parcel with its tracking number and see its full status history.
- FR-9. Anyone can search pickup points by city or name and see their type and free space.
- FR-10. Anyone can see the prices for each parcel size.

### 3.3 Shipments (client)
- FR-11. A client creates a shipment by choosing a parcel size, weight, recipient (by email), drop-off point, pickup point, and payment method.
- FR-12. The weight must not exceed the size's maximum. The pickup point must not be full.
- FR-13. The system generates a unique tracking number, a QR code (shipping label), and a 6-digit pickup PIN.
- FR-14. The price comes from the chosen service type. Card and wallet payments are marked paid at booking. Cash is paid at drop-off.
- FR-15. The sender can print the label and cancel the shipment before drop-off (paid amounts are refunded).
- FR-16. A client sees all parcels they sent or are receiving, with details and the tracking timeline.
- FR-17. The recipient sees the pickup PIN only once the parcel is ready for pickup.
- FR-18. A client sees their notifications and payment history.

### 3.4 Pickup point operations (agent)
- FR-19. The agent receives a drop-off by scanning the QR code or typing the tracking number. Only the drop-off point chosen at booking can accept it.
- FR-20. The agent hands a parcel to the recipient only after the correct PIN is entered. A PIN can be used only once.
- FR-21. The agent sees parcels on the shelf, arriving parcels, drop-offs waiting for a driver, parcels expiring within 2 days, and returns.
- FR-22. The agent sees current shelf load against maximum capacity.

### 3.5 Sorting and transport (sorting center and driver)
- FR-23. The sorting center sees parcels waiting for a task and assigns each one to one of its own drivers.
- FR-24. Task types: Collection (drop-off point to hub), Delivery (hub to pickup point), Return (pickup point back to the sender's drop-off point).
- FR-25. A parcel can have only one open task at a time, and the task type must match the parcel's status.
- FR-26. The driver sees their tasks with the from and to addresses, starts each task, and marks it done or failed with a reason.
- FR-27. A failed delivery sends the parcel back to the sorting center so it can be reassigned.
- FR-28. When a delivery is completed, the parcel becomes ready for pickup, a proof of delivery is recorded, a pickup deadline is set, and the recipient is notified.

### 3.6 Pickup deadline and returns
- FR-29. The pickup deadline is 14 days at shops and 7 days at lockers (configurable).
- FR-30. A background job checks every 15 minutes for parcels past their deadline. It marks them expired, opens a return request, and notifies both sender and recipient.
- FR-31. When the return task is completed, the parcel is marked returned to sender, the return request is closed, and the sender is notified.

### 3.7 Parcel status rules
- FR-32. A parcel moves only along these allowed steps:
  `Created → DroppedOff → CollectedByDriver → AtSortingCenter → OutForDelivery → ReadyForPickup → PickedUp`,
  with `OutForDelivery → AtSortingCenter` (failed delivery), `ReadyForPickup → Expired → ReturningToSender → ReturnedToSender`, and `Created → Cancelled`.
- FR-33. Every status change is saved in the parcel's history with the time and a location note.

### 3.8 Notifications
- FR-34. Clients get internal notifications when their parcel is dropped off, ready for pickup, collected, expired, or returned.
- FR-35. Clients can mark notifications as read, one at a time or all at once.

### 3.9 Administration
- FR-36. The admin sees all pending accounts and can approve or reject them, and can block any account.
- FR-37. The admin can list users by role, list all parcels filtered by status, and add or edit parcel sizes and prices.
- FR-38. The admin sees reports: parcels by status, revenue by month, pickup point load, failed deliveries, and returns. Revenue can be exported as CSV.
- FR-39. The admin sees the audit log, with the old and new values of every admin change.

### 3.10 Dashboards
- FR-40. After logging in, each role lands on its own dashboard with four headline numbers and its main list of work (see `SCREENS.md`).

## 4. Non-functional requirements

- NFR-1. Security: JWT tokens expire after 8 hours. Passwords are hashed. Secrets come from configuration, not from code.
- NFR-2. Audit: every table has `created_by`, `created_at`, `updated_by`, `updated_at`, filled in automatically. Admin changes are written to `audit_logs`. Password hashes are never written to the log.
- NFR-3. Logging: all requests and important events (logins, failed logins, status changes, errors) are logged with Serilog to the console and to daily files kept for 14 days.
- NFR-4. API documentation: all endpoints are documented and testable in Swagger at `/swagger`.
- NFR-5. Errors: the API returns clear JSON error messages, never stack traces.
- NFR-6. Usability: the website works on desktop and phone screens.
- NFR-7. Portability: the whole system starts with one `docker compose up` command.
- NFR-8. Reliability: database calls retry automatically after short connection drops.

## 5. Technology choices

| Need | Choice |
|---|---|
| Backend | ASP.NET Core 9 Web API (C#) |
| ORM | Entity Framework Core 9 |
| Database | PostgreSQL 16 |
| Logger | Serilog |
| API docs | Swagger (Swashbuckle) |
| Frontend | React + Vite + TypeScript |
| Deployment | Docker Compose (database, API, website) |
