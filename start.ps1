#Requires -Version 5.1
[CmdletBinding()]
param(
    [switch]$SkipBuild,
    [switch]$SkipWeb,
    [switch]$NoDemo,
    [string]$DbPrefix = $env:DbPrefix
)

$ErrorActionPreference = 'Stop'
function New-Hub36Secret {
    $bytes = New-Object byte[] 48
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    return [Convert]::ToBase64String($bytes)
}

$ports = [ordered]@{ Identity = 5101; Computer = 5102; Session = 5103; Food = 5104; Billing = 5105; Gateway = 5100 }
$busy = [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port
foreach ($port in $ports.Values) {
    if ($port -in $busy) { throw "Cổng $port đang được dùng. Nếu 36HUB đang chạy, hãy dừng bằng .\stop.ps1 trước." }
}
$original = @{}
foreach ($key in 'Demo','DbPrefix','JwtKey','InternalKey','WebRoot','ASPNETCORE_URLS','Logging__LogLevel__Default') {
    $original[$key] = [Environment]::GetEnvironmentVariable($key)
}
$started = @()
Push-Location -LiteralPath $PSScriptRoot
try {
    if (!$SkipBuild) {
        dotnet build 36HUB.slnx --nologo
        if ($LASTEXITCODE) { throw 'Biên dịch .NET thất bại.' }
        if (!$SkipWeb) {
            Push-Location -LiteralPath web
            try {
                if (!(Test-Path -LiteralPath node_modules)) {
                    if (Test-Path -LiteralPath package-lock.json) { npm.cmd ci } else { npm.cmd install }
                    if ($LASTEXITCODE) { throw 'Không cài được các gói giao diện.' }
                }
                npm.cmd run build
                if ($LASTEXITCODE) { throw 'Biên dịch giao diện thất bại.' }
            } finally { Pop-Location }
        }
    }
    if (!$SkipWeb -and !(Test-Path -LiteralPath 'web/dist/index.html')) {
        throw 'Chưa có web/dist/index.html. Hãy chạy lại không kèm -SkipBuild hoặc dùng -SkipWeb.'
    }
    if (!$env:SqlConnection) {
        SqlLocalDB.exe start MSSQLLocalDB
        if ($LASTEXITCODE) { throw 'Không khởi động được SQL Server LocalDB.' }
    }
    $env:Demo = if ($NoDemo -or $env:Demo -eq 'false') { 'false' } else { 'true' }
    if (!$DbPrefix) {
        $DbPrefix = if ($env:Demo -eq 'true') { 'NetHubDemo36_v2_' } else { 'NetHub36_v1_' }
    }
    $env:DbPrefix = $DbPrefix
    if (!$env:JwtKey) { $env:JwtKey = New-Hub36Secret }
    if (!$env:InternalKey) { $env:InternalKey = New-Hub36Secret }
    if (!$env:Logging__LogLevel__Default) { $env:Logging__LogLevel__Default = 'Warning' }
    $env:WebRoot = $null
    $run = Join-Path $PSScriptRoot '.run'
    $logs = Join-Path $PSScriptRoot '.logs'
    New-Item -Path $run,$logs -ItemType Directory -Force | Out-Null
    foreach ($name in $ports.Keys) {
        $env:ASPNETCORE_URLS = "http://127.0.0.1:$($ports[$name])"
        if ($name -eq 'Gateway' -and !$SkipWeb) { $env:WebRoot = Join-Path $PSScriptRoot 'web/dist' }
        $dir = Join-Path $PSScriptRoot "backend/$name/bin/Debug/net10.0"
        $process = Start-Process -FilePath (Join-Path $dir "$name.exe") -WorkingDirectory $dir -WindowStyle Hidden -PassThru `
            -RedirectStandardOutput (Join-Path $logs "$name.log") -RedirectStandardError (Join-Path $logs "$name.err.log")
        $started += $process
        Set-Content -LiteralPath (Join-Path $run "$name.pid") -Value $process.Id -Encoding ASCII
    }

    $deadline = [DateTime]::UtcNow.AddSeconds(90)
    foreach ($name in $ports.Keys) {
        $url = "http://127.0.0.1:$($ports[$name])"
        while ($true) {
            foreach ($process in $started) {
                if ($process.HasExited) { throw "Một dịch vụ đã dừng (PID $($process.Id)). Xem nhật ký trong $logs." }
            }
            if ([DateTime]::UtcNow -gt $deadline) { throw "$name chưa sẵn sàng. Xem nhật ký trong $logs." }
            try {
                if ((Invoke-RestMethod -Uri "$url/health" -TimeoutSec 3).status -eq 'ok') { break }
            } catch { Start-Sleep -Milliseconds 350 }
        }
        Write-Host "$name $url"
    }
    Write-Host "36HUB đã sẵn sàng tại http://127.0.0.1:5100  |  Swagger http://127.0.0.1:5100/swagger"
    Write-Host "Demo=$env:Demo  |  Tiền tố cơ sở dữ liệu $DbPrefix  |  Dừng bằng .\stop.ps1"
} catch {
    foreach ($process in $started) {
        if (!$process.HasExited) { Stop-Process -Id $process.Id -ErrorAction SilentlyContinue }
    }
    throw
} finally {
    foreach ($key in $original.Keys) { [Environment]::SetEnvironmentVariable($key, $original[$key]) }
    Pop-Location
}
