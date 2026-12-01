$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$backendDir = Join-Path $repoRoot 'Backend'
$cloudflared = Join-Path $env:LOCALAPPDATA 'cloudflared\cloudflared.exe'
$logFile = Join-Path $env:LOCALAPPDATA 'cloudflared\mobile-tunnel.log'
$defaultUrl = 'http://localhost:5271'

if (-not (Test-Path $cloudflared)) {
    Write-Error "cloudflared.exe not found at $cloudflared"
    exit 1
}

function Set-AppUrls([string]$targetUrl) {
    $files = @(
        (Join-Path $backendDir 'appsettings.json'),
        (Join-Path $backendDir 'appsettings.Development.json'),
        (Join-Path $backendDir 'bin\Debug\net10.0\appsettings.json'),
        (Join-Path $backendDir 'bin\Debug\net10.0\appsettings.Development.json')
    )
    foreach ($file in $files) {
        if (-not (Test-Path $file)) { continue }
        $json = Get-Content $file -Raw | ConvertFrom-Json
        if (-not $json.AppUrls) {
            $json | Add-Member -NotePropertyName AppUrls -NotePropertyValue ([pscustomobject]@{})
        }
        $json.AppUrls.FrontendBaseUrl = $targetUrl
        $json.AppUrls.ApiBaseUrl = $targetUrl
        $outJson = ($json | ConvertTo-Json -Depth 12) + [Environment]::NewLine
        [System.IO.File]::WriteAllText($file, $outJson, [System.Text.UTF8Encoding]::new($false))
    }
}

Remove-Item $logFile -ErrorAction SilentlyContinue
Write-Host "Starting Cloudflare Tunnel for mobile customer links -> http://localhost:5271 ..." -ForegroundColor Cyan

$proc = Start-Process -FilePath $cloudflared `
    -ArgumentList 'tunnel', '--url', 'http://localhost:5271', '--protocol', 'http2', '--no-autoupdate', '--logfile', $logFile `
    -NoNewWindow -PassThru

try {
    $tunnelUrl = $null
    for ($i = 0; $i -lt 30; $i++) {
        if ($proc.HasExited) {
            throw "cloudflared exited unexpectedly with code $($proc.ExitCode)."
        }
        if (Test-Path $logFile) {
            $content = Get-Content $logFile -Raw -ErrorAction SilentlyContinue
            if ($content -match 'https://[a-z0-9-]+\.trycloudflare\.com') {
                $tunnelUrl = $Matches[0]
                break
            }
        }
        Start-Sleep -Milliseconds 500
    }

    if (-not $tunnelUrl) {
        throw "Timed out waiting for trycloudflare.com URL. Check $logFile"
    }

    Set-AppUrls $tunnelUrl
    Write-Host ""
    Write-Host "Mobile Tunnel Active : $tunnelUrl" -ForegroundColor Green
    Write-Host "Teammate ngrok       : Keep running on https://localhost:7117" -ForegroundColor Gray
    Write-Host "AppUrls updated cleanly (live-reloaded by Backend). Press Ctrl+C to stop and revert to local LAN URL." -ForegroundColor Yellow
    Write-Host ""

    Wait-Process -Id $proc.Id
}
finally {
    if ($proc -and -not $proc.HasExited) {
        Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue
    }
    Set-AppUrls $defaultUrl
    Write-Host "Reverted AppUrls back to $defaultUrl." -ForegroundColor Cyan
}
