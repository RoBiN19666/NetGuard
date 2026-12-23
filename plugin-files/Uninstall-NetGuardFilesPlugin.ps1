[CmdletBinding()]
param(
    [string]$VeyonDir = '',
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'
$Port = 47010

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
$pluginPath = Join-Path $VeyonDir 'plugins\NetGuardFilesPlugin.dll'

if ($DryRun) {
    Write-Host "[dry-run] Будет удалён плагин: $pluginPath"
    Write-Host "[dry-run] Будет удалено правило брандмауэра NetGuardFiles-TCP (TCP $Port)"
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

if (Test-Path -LiteralPath $pluginPath) {
    Remove-Item -LiteralPath $pluginPath -Force
    Write-Host "Плагин удалён: $pluginPath" -ForegroundColor Green
}

& netsh.exe advfirewall firewall delete rule name="NetGuardFiles-TCP" | Out-Null
Write-Host "Правило брандмауэра удалено."

if ($service) {
    Start-Service -Name VeyonService -ErrorAction SilentlyContinue
}

Write-Host "Готово. Запустите Veyon Master заново."
