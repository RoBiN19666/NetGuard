[CmdletBinding()]
param(
    [string]$Token = '',
    [string]$SourceDir = $PSScriptRoot,
    [string]$InstallDir = 'C:\NetGuard',
    [string]$DataDir = 'C:\ProgramData\NetGuard',
    [int]$ControlPort = 47002,
    [int]$DiscoveryPort = 47001,
    [string]$ControlRemoteIp = 'localsubnet',
    [switch]$NoFirewallRules,
    [switch]$NoStart,
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'
$ServiceName = 'NetGuard'

if ($InstallDir -match '\s') {
    throw 'Путь установки не должен содержать пробелов (используйте, например, C:\NetGuard). Это ограничение sc.exe и Veyon.'
}

function Assert-Administrator {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'Запустите этот скрипт от имени администратора (правой кнопкой -> "Запуск от имени администратора").'
    }
}

function New-Token {
    $bytes = New-Object byte[] 24
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try {
        $rng.GetBytes($bytes)
    }
    finally {
        $rng.Dispose()
    }

    return (($bytes | ForEach-Object { $_.ToString('x2') }) -join '')
}

function Resolve-Token {
    param([string]$ExplicitToken, [string]$Directory)

    if (-not [string]::IsNullOrWhiteSpace($ExplicitToken)) {
        return $ExplicitToken.Trim()
    }

    $tokenFile = Join-Path $Directory 'token.txt'
    if (Test-Path -LiteralPath $tokenFile) {
        $value = (Get-Content -LiteralPath $tokenFile -Raw).Trim()
        if (-not [string]::IsNullOrWhiteSpace($value)) {
            return $value
        }
    }

    $generated = New-Token
    try {
        [System.IO.File]::WriteAllText($tokenFile, $generated, (New-Object System.Text.UTF8Encoding($false)))
        Write-Host "Создан новый токен и сохранён в $tokenFile" -ForegroundColor Yellow
    }
    catch {
        Write-Warning "Не удалось сохранить token.txt: $($_.Exception.Message)"
        Write-Warning "Запишите токен вручную: $generated"
    }

    return $generated
}

function Invoke-Netsh {
    param([string[]]$Arguments)

    $output = & netsh.exe @Arguments 2>&1
    $code = $LASTEXITCODE
    return [pscustomobject]@{
        ExitCode = $code
        Output   = (($output | ForEach-Object { "$_" }) -join "`n")
    }
}

function Remove-FirewallRule {
    param([string]$Name)

    $null = Invoke-Netsh @('advfirewall', 'firewall', 'delete', 'rule', "name=$Name")
}

function Add-InboundRule {
    param([string]$Name, [string]$Protocol, [int]$Port, [string]$RemoteIp)

    Remove-FirewallRule -Name $Name
    $result = Invoke-Netsh @(
        'advfirewall', 'firewall', 'add', 'rule',
        "name=$Name",
        'dir=in',
        'action=allow',
        "protocol=$Protocol",
        "localport=$Port",
        "remoteip=$RemoteIp",
        'profile=any'
    )

    if ($result.ExitCode -ne 0) {
        Write-Warning "Не удалось создать правило брандмауэра $Name : $($result.Output)"
    }
}

$files = @('NetGuardService.exe', 'NetGuardCli.exe', 'NetGuard.Common.dll')

if (-not $DryRun) {
    Assert-Administrator
}

Write-Host "=== Установка агента NetGuard ===" -ForegroundColor Cyan
Write-Host "Каталог программы: $InstallDir"
Write-Host "Каталог данных:    $DataDir"
Write-Host "Порт управления:   $ControlPort"
Write-Host ""

foreach ($file in $files) {
    $path = Join-Path $SourceDir $file
    if (-not (Test-Path -LiteralPath $path)) {
        throw "В папке $SourceDir не найден файл $file. Распакуйте пакет установки полностью."
    }
}

$resolvedToken = Resolve-Token -ExplicitToken $Token -Directory $SourceDir
$binPath = Join-Path $InstallDir 'NetGuardService.exe'

if ($DryRun) {
    Write-Host "[dry-run] Файлы найдены, токен получен (длина $($resolvedToken.Length))." -ForegroundColor Green
    Write-Host "[dry-run] Будет установлена служба $ServiceName из $binPath"
    Write-Host "[dry-run] Будут созданы правила брандмауэра для TCP $ControlPort и UDP $DiscoveryPort ($ControlRemoteIp)"
    Write-Host "[dry-run] Изменения в системе не вносились."
    exit 0
}

# --- остановка предыдущей версии -------------------------------------------------
$existing = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
if ($existing) {
    Write-Host "Останавливаю существующую службу..."
    try {
        Stop-Service -Name $ServiceName -Force -ErrorAction SilentlyContinue
        (Get-Service -Name $ServiceName).WaitForStatus('Stopped', [TimeSpan]::FromSeconds(15))
    }
    catch {
        Write-Warning "Служба не остановилась штатно: $($_.Exception.Message)"
    }

    & sc.exe delete $ServiceName | Out-Null
    Start-Sleep -Seconds 1
}

# --- файлы ---------------------------------------------------------------------
if (-not (Test-Path -LiteralPath $InstallDir)) {
    New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null
}

foreach ($file in $files) {
    Copy-Item -LiteralPath (Join-Path $SourceDir $file) -Destination (Join-Path $InstallDir $file) -Force
}

# Пользователи должны иметь возможность запускать CLI (кнопки Veyon работают
# в сеансе ученика), но не изменять файлы.
& icacls.exe $InstallDir /inheritance:r /grant:r `
    '*S-1-5-18:(OI)(CI)F' `
    '*S-1-5-32-544:(OI)(CI)F' `
    '*S-1-5-32-545:(OI)(CI)RX' `
    /T | Out-Null

# --- данные --------------------------------------------------------------------
if (-not (Test-Path -LiteralPath $DataDir)) {
    New-Item -ItemType Directory -Path $DataDir -Force | Out-Null
}

$logDir = Join-Path $DataDir 'logs'
if (-not (Test-Path -LiteralPath $logDir)) {
    New-Item -ItemType Directory -Path $logDir -Force | Out-Null
}

$config = [ordered]@{
    Token              = $resolvedToken
    ControlPort        = $ControlPort
    DiscoveryPort      = $DiscoveryPort
    EnableTcp          = $true
    ExtraBlockedRanges = @()
}

$configJson = $config | ConvertTo-Json -Depth 5
$configPath = Join-Path $DataDir 'config.json'
[System.IO.File]::WriteAllText($configPath, $configJson, (New-Object System.Text.UTF8Encoding($false)))

# Токен и состояние доступны только SYSTEM и администраторам.
& icacls.exe $DataDir /inheritance:r /grant:r `
    '*S-1-5-18:(OI)(CI)F' `
    '*S-1-5-32-544:(OI)(CI)F' `
    /T | Out-Null

# --- правила брандмауэра -------------------------------------------------------
if (-not $NoFirewallRules) {
    Add-InboundRule -Name 'NetGuard-Discovery-UDP' -Protocol 'UDP' -Port $DiscoveryPort -RemoteIp $ControlRemoteIp
    Add-InboundRule -Name 'NetGuard-Control-TCP' -Protocol 'TCP' -Port $ControlPort -RemoteIp $ControlRemoteIp

    # Старые правила от предыдущих самодельных скриптов.
    Remove-FirewallRule -Name 'BlockInternet'
    Remove-FirewallRule -Name 'BlockInternetV6'
    Write-Host "Правила брандмауэра для портов $ControlPort/UDP $DiscoveryPort созданы." -ForegroundColor Green
}
else {
    Write-Host "Правила брандмауэра не создавались (-NoFirewallRules)." -ForegroundColor Yellow
}

# --- служба --------------------------------------------------------------------
& sc.exe create $ServiceName binPath= $binPath start= auto obj= LocalSystem | Out-Null
if ($LASTEXITCODE -ne 0) {
    throw "Не удалось создать службу $ServiceName (код $LASTEXITCODE)."
}

& sc.exe description $ServiceName 'NetGuard: blocks internet access while keeping the local network available.' | Out-Null
& sc.exe failure $ServiceName reset= 86400 actions= restart/5000/restart/15000/restart/60000 | Out-Null

if (-not $NoStart) {
    & sc.exe start $ServiceName | Out-Null
    Start-Sleep -Seconds 2
}

$service = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
Write-Host ""
if ($service -and $service.Status -eq 'Running') {
    Write-Host "Служба NetGuard установлена и запущена." -ForegroundColor Green
}
else {
    Write-Warning "Служба установлена, но не запущена. Проверьте журнал: $DataDir\logs\startup-error.log"
    Write-Warning "Команда для запуска: sc.exe start $ServiceName"
}

Write-Host ""
Write-Host "Токен (нужен для кнопки включения и консоли учителя):" -ForegroundColor Cyan
Write-Host "  $resolvedToken"
Write-Host ""
Write-Host "Проверка: & '$InstallDir\NetGuardCli.exe' status"
Write-Host "Журнал:  $DataDir\logs\netguard.log"
Write-Host ""
Write-Host "Дальше: настройте кнопки в Veyon (Setup-VeyonButtons.ps1) на компьютере преподавателя."
