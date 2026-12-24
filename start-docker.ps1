#Requires -Version 5.1
[CmdletBinding()]
param([switch]$Build, [switch]$Stop)
$ErrorActionPreference = 'Stop'
$directory = 'D:\36HUB-Docker'
$localVM = Test-Path -LiteralPath "$directory\bin\docker.cmd"
$docker = if ($localVM) { "$directory\bin\docker.cmd" } else { 'docker' }
$previousHost = $env:DOCKER_HOST
$previousContext = $env:DOCKER_CONTEXT
Push-Location -LiteralPath $PSScriptRoot
try {
    if ($localVM) {
        $env:DOCKER_HOST = 'ssh://docker36'
        $env:DOCKER_CONTEXT = $null
    }
    if ($Stop) {
        & $docker compose down
        if ($LASTEXITCODE) { throw 'Could not stop 36HUB.' }
        if ($localVM) {
            $running = & $docker ps -q
            if (!$LASTEXITCODE -and !$running) { & "$directory\Stop.ps1" }
        }
        return
    }
    if ($localVM) {
        & "$directory\Start.ps1"
        $until = [DateTime]::UtcNow.AddSeconds(100)
        $ready = $false
        do {
            Start-Sleep -Seconds 2
            try {
                & $docker info --format '{{.ServerVersion}}' 2>$null | Out-Null
                $ready = $LASTEXITCODE -eq 0
            } catch { $ready = $false }
            if ($ready) { break }
        } while ([DateTime]::UtcNow -lt $until)
        if (!$ready) { throw 'Docker VM unavailable.' }
    }
    if (!(Test-Path -LiteralPath '.env')) {
        $project = if ($env:COMPOSE_PROJECT_NAME) { $env:COMPOSE_PROJECT_NAME } else { '36hub' }
        $volumes = & $docker volume ls --format '{{.Name}}'
        if ($LASTEXITCODE) { throw 'Could not check SQL volumes.' }
        if ($volumes -contains "${project}_data") {
            throw "Restore the original .env for ${project}_data or use a new COMPOSE_PROJECT_NAME."
        }
        & .\docker-env.ps1 -LocalVM:$localVM
    }
    $options = @('compose','up','-d')
    if ($Build) { $options += '--build' }
    & $docker @options
    if ($LASTEXITCODE) { throw 'Compose failed. Check docker compose logs.' }
    $binding = & $docker compose port gateway 8080
    if ($LASTEXITCODE -or $binding -notmatch ':(\d+)$') { throw 'Gateway port unavailable.' }
    $port = $Matches[1]
    if ($localVM) {
        if ($port -ne '5100') { throw 'The D: VM requires GATEWAY_PORT=5100.' }
        $port = '5120'
    }
    $url = "http://127.0.0.1:$port"
    $until = [DateTime]::UtcNow.AddSeconds(120)
    do {
        try {
            foreach ($name in 'Identity','Computer','Session','Food','Billing') {
                $spec = Invoke-RestMethod "$url/docs/$name/v1/swagger.json" -TimeoutSec 5
                if (!$spec.openapi) { throw "Waiting for $name" }
            }
            Write-Host "36HUB $url"
            return
        } catch { Start-Sleep -Seconds 2 }
    } while ([DateTime]::UtcNow -lt $until)
    throw 'API startup timed out. Check docker compose logs.'
} finally {
    $env:DOCKER_HOST = $previousHost
    $env:DOCKER_CONTEXT = $previousContext
    Pop-Location
}
