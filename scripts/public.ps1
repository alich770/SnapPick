# Puts the local Snappick site on the internet through a free Cloudflare quick tunnel.
#   powershell -ExecutionPolicy Bypass -File scripts\public.ps1
# Prints the public https address, writes it to .env as PUBLIC_URL (used in QR codes and email links)
# and restarts the containers. The address changes every time the tunnel starts; stop with scripts\public-stop.ps1.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$envFile = Join-Path $root '.env'
$log = Join-Path $env:TEMP 'snappick-tunnel.log'

if (-not (Test-Path $envFile)) { throw 'No .env file. Copy .env.example to .env first.' }
if (-not (Get-Command cloudflared -ErrorAction SilentlyContinue)) { throw 'cloudflared is not installed: winget install Cloudflare.cloudflared' }

$pidFile = Join-Path $env:TEMP 'snappick-tunnel.pid'

# Stop only the tunnel this script started before (never other cloudflared tunnels or the Cloudflared service).
if (Test-Path $pidFile) {
    Get-Process -Id (Get-Content $pidFile) -ErrorAction SilentlyContinue | Where-Object Name -eq 'cloudflared' | Stop-Process -Force
    Remove-Item $pidFile
}
Remove-Item $log -ErrorAction SilentlyContinue
$proc = Start-Process cloudflared -ArgumentList 'tunnel', '--no-autoupdate', '--url', 'http://localhost:3000', '--logfile', "`"$log`"" -WindowStyle Hidden -PassThru
Set-Content -Path $pidFile -Value $proc.Id

$url = $null
for ($i = 0; $i -lt 60 -and -not $url; $i++) {
    Start-Sleep -Seconds 1
    if (Test-Path $log) {
        $m = Select-String -Path $log -Pattern 'https://[a-z0-9-]+\.trycloudflare\.com' | Select-Object -First 1
        if ($m) { $url = $m.Matches[0].Value }
    }
}
if (-not $url) { throw "The tunnel didn't start. See $log" }

$lines = Get-Content $envFile | ForEach-Object { if ($_ -match '^PUBLIC_URL=') { "PUBLIC_URL=$url" } else { $_ } }
[IO.File]::WriteAllLines($envFile, [string[]]$lines, (New-Object Text.UTF8Encoding $false))

Push-Location $root
try { docker compose up -d | Out-Null } finally { Pop-Location }

Write-Host ''
Write-Host "Snappick is public at: $url" -ForegroundColor Green
Write-Host 'It stays online while this PC is awake and Docker is running.'
