# Writes PROFESSOR-ACCESS.txt: the public address and every demo login, ready to send to whoever reviews the project.
#   powershell -ExecutionPolicy Bypass -File scripts\access-sheet.ps1
# The file contains the private demo password, so it's git-ignored and must not be committed.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$envFile = Join-Path $root '.env'
$out = Join-Path $root 'PROFESSOR-ACCESS.txt'

$env = Get-Content $envFile
$url = ($env | Where-Object { $_ -match '^PUBLIC_URL=' }) -replace '^PUBLIC_URL=', ''
$password = ($env | Where-Object { $_ -match '^# DEMO_ACCOUNTS_PASSWORD=' }) -replace '^# DEMO_ACCOUNTS_PASSWORD=', ''
$emailHost = ($env | Where-Object { $_ -match '^EMAIL_HOST=' }) -replace '^EMAIL_HOST=', ''
$emailNote = if ($emailHost -eq 'mailpit' -or -not $emailHost) {
    'Emails (booking, ready-for-pickup with the pickup code, ...) are generated at every step and collected in the test inbox on the presenter''s PC (Mailpit, http://localhost:8025), which can be shown during the demo.'
} else {
    'Emails are sent for real at every step (booking, ready-for-pickup with the pickup code, ...). Use a real address as the recipient to receive them.'
}
if (-not $password) { throw 'DEMO_ACCOUNTS_PASSWORD not found in .env' }

$text = @"
SNAPPICK - Pickup Point Parcel Delivery Management System
Live demo: $url
(Online while the presenter's PC is running. Works on phones too.)

Password for every account below: $password

PUBLIC SITE ($url/login: just email and password, the account type is detected)
  Client (sender) ............ client@snappick.test
  Client (recipient) ......... lea@snappick.test
  Pickup point - Hamra shop .. agent@snappick.test        (drop-off point)
  Pickup point - Achrafieh ... achrafieh@snappick.test    (pickup point)
  Pickup point - Verdun ...... verdun@snappick.test       (locker)
  Pickup point - Jounieh ..... jounieh@snappick.test
  Pickup point - Byblos ...... byblos@snappick.test
  Driver ..................... driver@snappick.test
  Sorting center ............. hub@snappick.test

STAFF ($url/admin/login: staff accounts only work on this page)
  Operations manager ......... ops@snappick.test
  Administrator .............. admin@snappick.test

SUGGESTED WALKTHROUGH
 1. client@: Send a parcel (size M) to Lea Khoury, lea@snappick.test,
    drop-off Hamra shop #12, pickup Achrafieh relay #9. Open "Shipping label" (PDF with QR code).
 2. agent@: Receive drop-off, scan the label QR with the camera or type the tracking number.
 3. hub@: Dispatch, assign a Collection job to Karim Saad.
 4. driver@: "Picked up, start", then "Handed over" (record the parcel's condition).
 5. hub@ assigns a Delivery job; driver@ completes it.
 6. achrafieh@: Receive from driver, scan the parcel (it is now ready for pickup).
 7. lea@: open the parcel to see the 6-digit pickup code.
 8. achrafieh@: Customer pickup, enter the code and the collector's name
    (a wrong code is refused). Proof-of-pickup PDF is then available.
 Anytime: track the parcel on the map at $url/track (no login needed).
 ops@: exceptions, returns, driver dispatch, pickup point capacity, reports.
 admin@: approvals, staff, pickup points, service types and sizes (add, edit,
 switch off, delete), settings, audit log.
 Full pickup point: as admin@ or ops@, set a point's capacity to its current load;
 it then refuses new bookings, drop-offs and deliveries, and its agent sees a warning.

$emailNote
"@
[IO.File]::WriteAllText($out, $text, (New-Object Text.UTF8Encoding $false))
Write-Host "Written: $out"
