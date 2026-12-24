# SnapPick: Screens per user

What each user sees, starting from the first page of the website. Dashboard mockups are in `docs/wireframes/`.

## Public website (before login)

Every public page has the same header: SnapPick logo, menu (Track a parcel, Send a parcel, Find a pickup point, Prices, Become a partner), and **Log in** and **Sign up** buttons. After logging in, those buttons are replaced by **My dashboard**.

| Screen | Path | What it shows |
|---|---|---|
| Home | `/` | Headline, Send a parcel and Find a pickup point buttons, tracking box, how it works in 4 steps, prices, partner sign-up cards |
| Track a parcel | `/track` | Enter a tracking number, then see the status, pickup point, deadline, and full timeline |
| Find a pickup point | `/pickup-points` | Search by city or name. Cards show type (shop or locker), address, and free space |
| Prices | `/pricing` | One card per parcel size: price, dimensions, max weight |
| Become a partner | `/partners` | Apply as a pickup point, driver, or sorting center |
| Send a parcel | `/send` | Clients go to the booking form. Others are asked to sign up or log in |
| Log in | `/login` | Choose role (4 tabs: client, pickup point, driver, sorting center), then email and password |
| Sign up | `/signup` | Choose role (4 tabs). Each role has its own form. Partner accounts show "Application received" and wait for approval |

## Client (after login, `/client`)

| Screen | What it shows |
|---|---|
| Dashboard | Welcome, 4 numbers (in transit, ready for pickup, delivered, spent this month), recent shipments, Send a parcel button |
| Send a parcel | Choose size, weight, recipient email, drop-off point, pickup point, payment method. Shows the total |
| My shipments | All, sent, and received parcels with route, recipient, price, and status |
| Parcel detail | QR shipping label (sender) or pickup PIN (recipient), details, payment status, tracking timeline, cancel button |
| Notifications | Parcel updates, unread ones highlighted, mark all as read |
| Payments | Each payment: parcel, date, method, amount, status |
| Pickup points | Same finder as the public site |

## Agent / pickup point (after login, `/agent`)

| Screen | What it shows |
|---|---|
| Dashboard | Point name, type, address, capacity used. 4 numbers (on shelf, arriving, picked up today, expiring soon). Parcel lists in tabs |
| Receive drop-off | Scan QR or type tracking number, then confirm. Cash payments are marked paid here |
| Customer pickup | Scan the parcel and enter the recipient's 6-digit PIN, then hand it over |
| Parcels | Tabs: On shelf, Arriving, Drop-offs for driver, Expiring soon, Returns |

## Driver (after login, `/driver`)

| Screen | What it shows |
|---|---|
| Dashboard | Vehicle and hub. 4 numbers (open tasks, to collect, to deliver, failed). Task list with from and to addresses and Start, Delivered or Done, and Failed buttons |
| History | All tasks, including completed and failed ones |

## Sorting center (after login, `/sorting`)

| Screen | What it shows |
|---|---|
| Dashboard | Hub name and capacity. 4 numbers (at the hub, waiting collection, open tasks, returns). Parcels waiting for a task, each with a driver picker and an Assign button |
| Transfers | Open or all tasks the hub scheduled, with driver, route, and status |

## Admin (`/admin/login`, then `/admin`)

Admins don't appear on the public log-in page. They open `/admin/login` directly.

| Screen | What it shows |
|---|---|
| Dashboard | 4 numbers (parcels today, revenue this month, pickup points, pending approvals). Accounts waiting for approval with Approve and Reject buttons |
| Users and approvals | Tabs per role, pending-only filter, approve and block buttons. The Admin tab has an "Add an admin" form |
| All parcels | Latest 200 parcels with a status filter |
| Pricing | Parcel sizes with max weight and price. Add and edit |
| Reports | Parcels by status, revenue by month (CSV export), pickup point capacity, failed deliveries |
| Audit log | Every admin change. Click a row to see the values before and after |

## Demo walkthrough

All demo accounts use the password `SnapPick123!`.

1. Open the home page and track a parcel without logging in.
2. Log in as **client@snappick.test** and send a parcel to `lea@snappick.test` from Hamra shop #12 to Locker Verdun L2. Show the QR label.
3. Log in as **agent@snappick.test** (Hamra) and receive the drop-off with the tracking number.
4. Log in as **hub@snappick.test** and assign a Collection task to Karim.
5. Log in as **driver@snappick.test**, then Start and Done. Back at the hub, assign a Delivery task. Driver: Start and Delivered.
6. Log in as **lea@snappick.test** and see the notification and the pickup PIN.
7. Log in as **verdun@snappick.test** and confirm the pickup with the PIN.
8. Open `/admin/login`, log in as **admin@snappick.test**, and show reports, the audit log, and approving a new partner sign-up.
