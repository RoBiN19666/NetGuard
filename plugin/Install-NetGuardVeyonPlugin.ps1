[CmdletBinding()]
param(
    [string]$VeyonDir = '',
    [string]$PluginDll = '',
    [switch]$Quiet,
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'

function Assert-Administrator {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'Установка плагина в папку Veyon требует прав администратора. Запустите скрипт от имени администратора.'
    }
}

function Find-VeyonDirectory {
    param([string]$Explicit)

    if (-not [string]::IsNullOrWhiteSpace($Explicit)) {
        $path = (Resolve-Path -LiteralPath $Explicit).Path
        if (-not (Test-Path -LiteralPath (Join-Path $path 'veyon-core.dll'))) {
            throw "В каталоге $path не найден veyon-core.dll. Укажите каталог установки Veyon."
        }
        return $path
    }

    $candidates = New-Object System.Collections.ArrayList
    if ($env:ProgramFiles) {
        [void]$candidates.Add((Join-Path $env:ProgramFiles 'Veyon'))
    }
    if (${env:ProgramFiles(x86)}) {
        [void]$candidates.Add((Join-Path ${env:ProgramFiles(x86)} 'Veyon'))
    }

    try {
        $uninstall = Get-ItemProperty 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue |
            Where-Object { $_.DisplayName -like 'Veyon*' -and $_.InstallLocation } |
            Select-Object -First 1
        if ($uninstall) {
            [void]$candidates.Add($uninstall.InstallLocation)
        }
    }
    catch {
        # ignore
    }

    foreach ($candidate in $candidates) {
        if (Test-Path -LiteralPath (Join-Path $candidate 'veyon-core.dll')) {
            return (Resolve-Path -LiteralPath $candidate).Path
        }
    }

    throw 'Не удалось найти каталог установки Veyon. Укажите его вручную: -VeyonDir "C:\Program Files\Veyon".'
}

$VeyonDir = Find-VeyonDirectory -Explicit $VeyonDir
$pluginDir = Join-Path $VeyonDir 'plugins'
if (-not (Test-Path -LiteralPath $pluginDir)) {
    throw "В каталоге Veyon нет папки plugins: $pluginDir"
}

if ([string]::IsNullOrWhiteSpace($PluginDll)) {
    $PluginDll = Join-Path $PSScriptRoot 'NetGuardVeyonPlugin.dll'
}

if (-not (Test-Path -LiteralPath $PluginDll)) {
    throw "Не найден файл плагина: $PluginDll"
}

$coreVersion = (Get-Item (Join-Path $VeyonDir 'veyon-core.dll')).VersionInfo.FileVersion
Write-Host "Veyon: $VeyonDir (версия $coreVersion)" -ForegroundColor Cyan
Write-Host "Плагин: $PluginDll"

if ($coreVersion -notlike '4.9.*') {
    Write-Warning "Плагин собран для Veyon 4.9.7 (Qt 6.8.3). Для версии $coreVersion он может не загрузиться — проверьте после установки."
}

$target = Join-Path $pluginDir 'NetGuardVeyonPlugin.dll'

if ($DryRun) {
    Write-Host ""
    Write-Host "[dry-run] Будет скопирован файл:" -ForegroundColor Yellow
    Write-Host "  $PluginDll -> $target"
    Write-Host "[dry-run] Служба VeyonService будет остановлена и запущена снова."
    Write-Host "[dry-run] Изменения не вносились."
    exit 0
}

Assert-Administrator

# Освобождаем DLL: служба Veyon загружает плагины и держит файл открытым.
$service = Get-Service -Name VeyonService -ErrorAction SilentlyContinue
$serviceWasRunning = $service -and $service.Status -eq 'Running'

if ($serviceWasRunning) {
    Write-Host "Останавливаю службу VeyonService..."
    Stop-Service -Name VeyonService -Force
    (Get-Service -Name VeyonService).WaitForStatus('Stopped', [TimeSpan]::FromSeconds(20))
}

$masterWasRunning = $false
try {
    $masters = Get-Process -Name 'veyon-master' -ErrorAction SilentlyContinue
    if ($masters -and -not $Quiet) {
        Write-Host "Закрываю Veyon Master (после установки запустите его снова)..."
        $masterWasRunning = $true
        $masters | Stop-Process -Force
        Start-Sleep -Milliseconds 500
    }
}
catch {
    Write-Warning "Не удалось закрыть Veyon Master: $($_.Exception.Message)"
}

try {
    Copy-Item -LiteralPath $PluginDll -Destination $target -Force
    Write-Host "Плагин скопирован: $target" -ForegroundColor Green
}
catch {
    if ($serviceWasRunning) {
        Start-Service -Name VeyonService -ErrorAction SilentlyContinue
    }
    throw "Не удалось скопировать плагин: $($_.Exception.Message)"
}

if ($service) {
    Write-Host "Запускаю службу VeyonService..."
    try {
        Start-Service -Name VeyonService
        (Get-Service -Name VeyonService).WaitForStatus('Running', [TimeSpan]::FromSeconds(20))
    }
    catch {
        Write-Warning "Служба Veyon не запустилась с плагином. Удаляю плагин и возвращаю службу..."
        Remove-Item -LiteralPath $target -Force -ErrorAction SilentlyContinue
        Start-Service -Name VeyonService -ErrorAction SilentlyContinue
        throw "Плагин несовместим с этой версией Veyon: $($_.Exception.Message)"
    }
}

# Проверка: veyon-cli загружает DLL и показывает плагин в списке.
$cli = Join-Path $VeyonDir 'veyon-cli.exe'
if (Test-Path -LiteralPath $cli) {
    Start-Sleep -Milliseconds 500
    $output = & $cli plugin show 2>&1 | Out-String
    if ($output -match 'NetGuard') {
        Write-Host "Проверка: Veyon видит плагин NetGuard." -ForegroundColor Green
    }
    else {
        Write-Warning "Veyon не показал плагин NetGuard в списке. Проверьте версию Veyon и журнал службы."
        Write-Warning ($output.Trim())
    }
}

Write-Host ""
Write-Host "Готово." -ForegroundColor Green
if ($masterWasRunning) {
    Write-Host "Запустите Veyon Master заново — кнопки «Выключить интернет» и «Включить интернет» будут в панели."
}
else {
    Write-Host "Перезапустите Veyon Master, если он был открыт."
}
