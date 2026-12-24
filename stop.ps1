#Requires -Version 5.1
$ErrorActionPreference = 'Stop'
foreach ($name in 'Gateway','Billing','Food','Session','Computer','Identity') {
    $pidFile = Join-Path $PSScriptRoot ".run/$name.pid"
    if (!(Test-Path -LiteralPath $pidFile)) { continue }
    $savedId = [int](Get-Content -LiteralPath $pidFile -Raw)
    $process = Get-Process -Id $savedId -ErrorAction SilentlyContinue
    $expected = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot "backend/$name/bin/Debug/net10.0/$name.exe"))
    if ($process -and $process.Path -eq $expected) {
        Stop-Process -InputObject $process
        $process.WaitForExit()
        Write-Host "Đã dừng $name."
    }
    Remove-Item -LiteralPath $pidFile
}
