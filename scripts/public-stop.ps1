# Takes Snappick off the internet: stops the Cloudflare tunnel and points links back to localhost.
#   powershell -ExecutionPolicy Bypass -File scripts\public-stop.ps1
$root = Split-Path $PSScriptRoot -Parent
$envFile = Join-Path $root '.env'

$pidFile = Join-Path $env:TEMP 'snappick-tunnel.pid'

# Stop only the tunnel scripts\public.ps1 started (other cloudflared tunnels and the Cloudflared service keep running).
if (Test-Path $pidFile) {
    Get-Process -Id (Get-Content $pidFile) -ErrorAction SilentlyContinue | Where-Object Name -eq 'cloudflared' | Stop-Process -Force
    Remove-Item $pidFile
}
if (Test-Path $envFile) {
    $lines = Get-Content $envFile | ForEach-Object { if ($_ -match '^PUBLIC_URL=') { 'PUBLIC_URL=http://localhost:3000' } else { $_ } }
    [IO.File]::WriteAllLines($envFile, [string[]]$lines, (New-Object Text.UTF8Encoding $false))
}
Push-Location $root
try { docker compose up -d | Out-Null } finally { Pop-Location }
Write-Host 'Tunnel stopped. Snappick is only on http://localhost:3000 again.'
