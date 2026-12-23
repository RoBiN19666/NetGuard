[CmdletBinding()]
param(
    [string]$VeyonDir = '',
    [switch]$KeepPassword,
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'
$RegistryPath = 'HKLM:\SOFTWARE\NetGuard'
$ValueName = 'MasterPassword'

function Find-VeyonDirectory {
    param([string]$Explicit)

    if (-not [string]::IsNullOrWhiteSpace($Explicit) -and
        (Test-Path -LiteralPath (Join-Path $Explicit 'veyon-core.dll'))) {
        return (Resolve-Path -LiteralPath $Explicit).Path
    }

    foreach ($candidate in @((Join-Path $env:ProgramFiles 'Veyon'), (Join-Path ${env:ProgramFiles(x86)} 'Veyon'))) {
        if (Test-Path -LiteralPath (Join-Path $candidate 'veyon-core.dll')) {
            return (Resolve-Path -LiteralPath $candidate).Path
        }
    }

    throw 'Не удалось найти каталог установки Veyon.'
}

$VeyonDir = Find-VeyonDirectory -Explicit $VeyonDir
$pluginPath = Join-Path $VeyonDir 'plugins\NetGuardMasterLockPlugin.dll'

if ($DryRun) {
    Write-Host "[dry-run] Будет удалён плагин: $pluginPath"
    if (-not $KeepPassword) {
        Write-Host "[dry-run] Будет удалён пароль HKLM\SOFTWARE\NetGuard\$ValueName"
    }
    exit 0
}

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Запустите скрипт от имени администратора.'
}

$service = Get-Service -Name VeyonService -ErrorAction SilentlyContinue
if ($service -and $service.Status -eq 'Running') {
    Stop-Service -Name VeyonService -Force
    $service.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(20))
}

Get-Process -Name 'veyon-master' -ErrorAction SilentlyContinue | Stop-Process -Force
Get-Process -Name 'veyon-configurator' -ErrorAction SilentlyContinue | Stop-Process -Force

if (Test-Path -LiteralPath $pluginPath) {
    Remove-Item -LiteralPath $pluginPath -Force
    Write-Host "Плагин удалён: $pluginPath" -ForegroundColor Green
}

if (-not $KeepPassword -and (Test-Path -LiteralPath $RegistryPath)) {
    Remove-ItemProperty -Path $RegistryPath -Name $ValueName -ErrorAction SilentlyContinue
    Remove-ItemProperty -Path $RegistryPath -Name 'MasterPasswordEnabled' -ErrorAction SilentlyContinue
    Remove-ItemProperty -Path $RegistryPath -Name 'MasterPasswordMaxAttempts' -ErrorAction SilentlyContinue
    Write-Host "Пароль удалён."
}

if ($service) {
    Start-Service -Name VeyonService -ErrorAction SilentlyContinue
}

Write-Host "Готово. Запустите Veyon Master заново."
