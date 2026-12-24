#Requires -Version 5.1
param([switch]$LocalVM)
$ErrorActionPreference = 'Stop'
$target = Join-Path $PSScriptRoot '.env'
if (Test-Path -LiteralPath $target) { throw 'Existing .env preserved. Do not regenerate keys for an existing SQL volume.' }
$rng = [Security.Cryptography.RandomNumberGenerator]::Create()
function New-Hub36Password {
    $bytes = New-Object byte[] 32
    $rng.GetBytes($bytes)
    return 'H36_' + [BitConverter]::ToString($bytes).Replace('-', '').ToLowerInvariant()
}
try {
    $lines = foreach ($name in 'MSSQL_SA_PASSWORD','SQL_IDENTITY','SQL_COMPUTER','SQL_SESSION','SQL_FOOD','SQL_BILLING','JWT_KEY','INTERNAL_KEY','ADMIN_PASSWORD') {
        "$name=$(New-Hub36Password)"
    }
    # The isolated VM forwards its port only to 127.0.0.1:5120 on the host.
    if ($LocalVM) { $lines += 'GATEWAY_BIND=0.0.0.0' }
    New-Item -ItemType File -Path $target -ErrorAction Stop | Out-Null
    if ($env:OS -eq 'Windows_NT') {
        $sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
        icacls.exe $target /inheritance:r /grant:r "*${sid}:F" "*S-1-5-18:F" "*S-1-5-32-544:F" | Out-Null
        if ($LASTEXITCODE) { throw 'Cannot protect .env' }
    } else {
        chmod 600 $target
        if ($LASTEXITCODE) { throw 'Cannot protect .env' }
    }
    Set-Content -LiteralPath $target -Value $lines -Encoding ascii
} finally { $rng.Dispose() }
