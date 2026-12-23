[CmdletBinding()]
param(
    [string]$VeyonDir = '',
    [string]$PluginDll = '',
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'
$Port = 47010

function Assert-Administrator {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'Для установки плагина в папку Veyon и правила брандмауэра нужны права администратора.'
    }
}

function Find-VeyonDirectory {
    param([string]$Explicit)

    if (-not [string]::IsNullOrWhiteSpace($Explicit)) {
        $path = (Resolve-Path -LiteralPath $Explicit).Path
        if (-not (Test-Path -LiteralPath (Join-Path $path 'veyon-core.dll'))) {
            throw "В каталоге $path не найден veyon-core.dll."
        }
        return $path
    }

    foreach ($candidate in @((Join-Path $env:ProgramFiles 'Veyon'), (Join-Path ${env:ProgramFiles(x86)} 'Veyon'))) {
        if (Test-Path -LiteralPath (Join-Path $candidate 'veyon-core.dll')) {
            return (Resolve-Path -LiteralPath $candidate).Path
        }
    }

    throw 'Не удалось найти каталог установки Veyon. Укажите его вручную: -VeyonDir "C:\Program Files\Veyon".'
}

$VeyonDir = Find-VeyonDirectory -Explicit $VeyonDir
if ([string]::IsNullOrWhiteSpace($PluginDll)) {
    $PluginDll = Join-Path $PSScriptRoot 'NetGuardFilesPlugin.dll'
}
if (-not (Test-Path -LiteralPath $PluginDll)) {
    throw "Не найден файл плагина: $PluginDll"
}

$coreVersion = (Get-Item (Join-Path $VeyonDir 'veyon-core.dll')).VersionInfo.FileVersion
Write-Host "Veyon: $VeyonDir (версия $coreVersion)" -ForegroundColor Cyan
Write-Host "Плагин: $PluginDll"

if ($coreVersion -notlike '4.9.*') {
    Write-Warning "Плагин собран для Veyon 4.9.7 (Qt 6.8.3). Для версии $coreVersion возможна несовместимость."
}

$pluginTarget = Join-Path $VeyonDir 'plugins\NetGuardFilesPlugin.dll'

if ($DryRun) {
    Write-Host ""
    Write-Host "[dry-run] Плагин будет скопирован в: $pluginTarget" -ForegroundColor Yellow
    Write-Host "[dry-run] Будет создано правило брандмауэра: TCP $Port, только локальная подсеть"
    Write-Host "[dry-run] Служба VeyonService будет остановлена и запущена снова."
    Write-Host "[dry-run] Устанавливается на ПК преподавателя и ученические ПК; учётные записи Windows не нужны."
    exit 0
}

Assert-Administrator

$service = Get-Service -Name VeyonService -ErrorAction SilentlyContinue
if ($service -and $service.Status -eq 'Running') {
    Write-Host "Останавливаю службу VeyonService..."
    Stop-Service -Name VeyonService -Force
    $service.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(20))
}

Get-Process -Name 'veyon-master' -ErrorAction SilentlyContinue | Stop-Process -Force

try {
    Copy-Item -LiteralPath $PluginDll -Destination $pluginTarget -Force
    Write-Host "Плагин скопирован: $pluginTarget" -ForegroundColor Green

    & netsh.exe advfirewall firewall delete rule name="NetGuardFiles-TCP" | Out-Null
    & netsh.exe advfirewall firewall add rule name="NetGuardFiles-TCP" dir=in action=allow protocol=TCP localport=$Port remoteip=localsubnet profile=any | Out-Null
    Write-Host "Правило брандмауэра для TCP $Port создано." -ForegroundColor Green
}
finally {
    if ($service) {
        Write-Host "Запускаю службу VeyonService..."
        Start-Service -Name VeyonService -ErrorAction SilentlyContinue
    }
}

$cli = Join-Path $VeyonDir 'veyon-cli.exe'
if (Test-Path -LiteralPath $cli) {
    Start-Sleep -Milliseconds 500
    $output = & $cli plugin show 2>&1 | Out-String
    if ($output -match 'NetGuardFiles') {
        Write-Host "Проверка: Veyon видит плагин NetGuardFiles." -ForegroundColor Green
    }
    else {
        Write-Warning "Veyon не показал NetGuardFiles в списке плагинов."
        Write-Warning ($output.Trim())
    }
}

Write-Host ""
Write-Host "Готово. Запустите Veyon Master заново." -ForegroundColor Green
Write-Host "Плагин нужно установить и на ПК преподавателя, и на ученические ПК."
