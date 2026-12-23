[CmdletBinding()]
param(
    [string]$InstallDir = 'C:\NetGuard',
    [string]$DataDir = 'C:\ProgramData\NetGuard',
    [switch]$RemoveData,
    [switch]$RemoveInstallDir
)

$ErrorActionPreference = 'Stop'
$ServiceName = 'NetGuard'

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Запустите этот скрипт от имени администратора.'
}

Write-Host "=== Удаление агента NetGuard ===" -ForegroundColor Cyan

# Разблокируем интернет, чтобы удаление не оставило правила в системе.
$cli = Join-Path $InstallDir 'NetGuardCli.exe'
if (Test-Path -LiteralPath $cli) {
    $token = ''
    $configPath = Join-Path $DataDir 'config.json'
    if (Test-Path -LiteralPath $configPath) {
        try {
            $token = (Get-Content -LiteralPath $configPath -Raw | ConvertFrom-Json).Token
        }
        catch {
            $token = ''
        }
    }

    if (-not [string]::IsNullOrWhiteSpace($token)) {
        & $cli on $token | Out-Null
        Start-Sleep -Milliseconds 500
    }
}

$service = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
if ($service) {
    try {
        Stop-Service -Name $ServiceName -Force -ErrorAction SilentlyContinue
        (Get-Service -Name $ServiceName).WaitForStatus('Stopped', [TimeSpan]::FromSeconds(15))
    }
    catch {
        Write-Warning "Не удалось остановить службу: $($_.Exception.Message)"
    }

    & sc.exe delete $ServiceName | Out-Null
    Start-Sleep -Seconds 1
    Write-Host "Служба удалена." -ForegroundColor Green
}
else {
    Write-Host "Служба не установлена."
}

# Правила брандмауэра
& netsh.exe advfirewall firewall delete rule name="NetGuard-Control-TCP" | Out-Null
& netsh.exe advfirewall firewall delete rule name="NetGuard-Discovery-UDP" | Out-Null
& netsh.exe advfirewall firewall delete rule name="NetGuard-Block-Internet-v4" | Out-Null
& netsh.exe advfirewall firewall delete rule name="NetGuard-Block-Internet-v6" | Out-Null
Write-Host "Правила брандмауэра NetGuard удалены." -ForegroundColor Green

if ($RemoveInstallDir) {
    if (Test-Path -LiteralPath $InstallDir) {
        Remove-Item -LiteralPath $InstallDir -Recurse -Force
        Write-Host "Каталог $InstallDir удалён."
    }
}

if ($RemoveData) {
    if (Test-Path -LiteralPath $DataDir) {
        Remove-Item -LiteralPath $DataDir -Recurse -Force
        Write-Host "Каталог $DataDir удалён."
    }
}

Write-Host "Готово." -ForegroundColor Green
