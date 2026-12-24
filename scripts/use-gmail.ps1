# Switches Snappick to send real email through your Gmail account.
#   powershell -ExecutionPolicy Bypass -File scripts\use-gmail.ps1
# You need a Gmail app password: Google account > Security > 2-Step Verification > App passwords.
# The password is written only to .env (git-ignored) and is never shown on screen.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$envFile = Join-Path $root '.env'
if (-not (Test-Path $envFile)) { throw 'No .env file. Copy .env.example to .env first.' }

$address = (Read-Host 'Gmail address').Trim()
if ($address -notmatch '^[^@\s]+@[^@\s]+\.[^@\s]+$') { throw "That doesn't look like an email address." }
$secure = Read-Host 'Gmail app password (16 letters, spaces are fine)' -AsSecureString
$password = [Runtime.InteropServices.Marshal]::PtrToStringBSTR([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)) -replace '\s', ''
if ($password.Length -ne 16) { Write-Warning 'App passwords are 16 letters. Check you used an app password, not your normal Gmail password.' }

$values = @{
    EMAIL_HOST = 'smtp.gmail.com'; EMAIL_PORT = '587'; EMAIL_SECURITY = 'StartTls'
    EMAIL_USER = $address; EMAIL_PASSWORD = $password; EMAIL_FROM = $address
}
$lines = Get-Content $envFile | ForEach-Object {
    $key = ($_ -split '=', 2)[0]
    if ($values.ContainsKey($key)) { "$key=$($values[$key])" } else { $_ }
}
[IO.File]::WriteAllLines($envFile, [string[]]$lines, (New-Object Text.UTF8Encoding $false))

Push-Location $root
try { docker compose up -d api | Out-Null } finally { Pop-Location }
Write-Host ''
Write-Host "Done. Snappick now sends email from $address." -ForegroundColor Green
Write-Host 'Book a parcel to your own email address to see one arrive.'
