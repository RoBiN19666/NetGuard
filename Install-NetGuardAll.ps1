[CmdletBinding()]
param(
    [string]$VeyonDir = '',
    [switch]$SkipFiles,
    [switch]$IncludeMasterLock,
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'
$FilesPort = 47010

$currentIdentity = [Security.Principal.WindowsIdentity]::GetCurrent()
$currentPrincipal = New-Object Security.Principal.WindowsPrincipal($currentIdentity)
$isAdmin = $currentPrincipal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

if (-not $isAdmin -and -not $DryRun) {
    Write-Host 'Запрашиваю права администратора...' -ForegroundColor Yellow

    $hostExecutable = Join-Path $PSHOME 'powershell.exe'
    if (-not (Test-Path -LiteralPath $hostExecutable)) {
        $hostExecutable = Join-Path $PSHOME 'pwsh.exe'
    }
    if (-not (Test-Path -LiteralPath $hostExecutable)) {
        $hostExecutable = (Get-Process -Id $PID).Path
    }
    $arguments = @(
        '-NoProfile',
        '-ExecutionPolicy', 'Bypass',
        '-File', ('"{0}"' -f $PSCommandPath)
    )

    foreach ($key in $PSBoundParameters.Keys) {
        if ($key -eq 'DryRun') {
            continue
        }

        $value = $PSBoundParameters[$key]
        if ($value -is [switch]) {
            if ($value.IsPresent) {
                $arguments += "-$key"
            }
        }
        else {
            $arguments += "-$key"
            $arguments += ('"{0}"' -f $value)
        }
    }

    try {
        Start-Process -FilePath $hostExecutable -ArgumentList $arguments -Verb RunAs -Wait
    }
    catch {
        Write-Host "Не удалось получить права администратора: $($_.Exception.Message)" -ForegroundColor Red
        Write-Host 'Запустите файл ещё раз и подтвердите запрос UAC.'
        Read-Host 'Нажмите Enter для выхода'
    }

    exit
}

function Assert-Administrator {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'Запустите PowerShell от имени администратора.'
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

function Assert-Copied {
    param([string]$Source, [string]$Target)

    $sourceItem = Get-Item -LiteralPath $Source
    $targetItem = Get-Item -LiteralPath $Target -ErrorAction Stop
    if ($targetItem.Length -ne $sourceItem.Length) {
        throw "Файл $Target не обновился: ожидалось $($sourceItem.Length) байт, получено $($targetItem.Length). Скорее всего, DLL занята процессом Veyon. Закройте сеансы/перезагрузите ПК и повторите."
    }
}

$VeyonDir = Find-VeyonDirectory -Explicit $VeyonDir
$pluginsDir = Join-Path $VeyonDir 'plugins'

$blockDll = Join-Path $PSScriptRoot 'plugin\NetGuardVeyonPlugin.dll'
$filesDll = Join-Path $PSScriptRoot 'plugin-files\NetGuardFilesPlugin.dll'
$lockDll = Join-Path $PSScriptRoot 'plugin-masterlock\NetGuardMasterLockPlugin.dll'

if (-not (Test-Path -LiteralPath $blockDll)) {
    throw "Не найден $blockDll. Распакуйте общий архив NetGuard-1.0.0.zip целиком и запустите скрипт из его корня."
}

if (-not $SkipFiles -and -not (Test-Path -LiteralPath $filesDll)) {
    throw "Не найден $filesDll. Распакуйте общий архив целиком."
}

if ($IncludeMasterLock -and -not (Test-Path -LiteralPath $lockDll)) {
    throw "Не найден $lockDll. Распакуйте общий архив целиком."
}

$installLock = $IncludeMasterLock

Write-Host "Veyon: $VeyonDir" -ForegroundColor Cyan
Write-Host "Блокировка интернета: $blockDll"
if (-not $SkipFiles) {
    Write-Host "Передача файлов: $filesDll"
}
if ($installLock) {
    Write-Host "Пароль Veyon Master: $lockDll"
}

if ($DryRun) {
    Write-Host ""
    Write-Host "[dry-run] Будут установлены:" -ForegroundColor Yellow
    Write-Host "  NetGuardVeyonPlugin.dll -> $pluginsDir"
    if (-not $SkipFiles) {
        Write-Host "  NetGuardFilesPlugin.dll -> $pluginsDir"
        Write-Host "  правило брандмауэра NetGuardFiles-TCP (TCP $FilesPort, локальная подсеть)"
    }
    if ($installLock) {
        Write-Host "  NetGuardMasterLockPlugin.dll -> $pluginsDir";
    }
    if (-not $installLock) {
        Write-Host "  Пароль Veyon Master не устанавливается (добавьте -IncludeMasterLock)."
    }
    Write-Host "[dry-run] Служба VeyonService и Veyon Master/Configurator будут перезапущены."
    exit 0
}

Assert-Administrator

$service = Get-Service -Name VeyonService -ErrorAction SilentlyContinue
if ($service -and $service.Status -eq 'Running') {
    Write-Host "Останавливаю VeyonService..."
    Stop-Service -Name VeyonService -Force
    $service.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(20))
}

Get-Process -Name 'veyon-master' -ErrorAction SilentlyContinue | Stop-Process -Force
Get-Process -Name 'veyon-configurator' -ErrorAction SilentlyContinue | Stop-Process -Force
Get-Process -Name 'veyon-worker','veyon-server' -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Seconds 1

try {
    Unblock-File -LiteralPath $blockDll -ErrorAction SilentlyContinue
    $blockTarget = Join-Path $pluginsDir 'NetGuardVeyonPlugin.dll'
    Copy-Item -LiteralPath $blockDll -Destination $blockTarget -Force
    Assert-Copied -Source $blockDll -Target $blockTarget
    Write-Host "Установлена блокировка интернета." -ForegroundColor Green

    if (-not $SkipFiles) {
        Unblock-File -LiteralPath $filesDll -ErrorAction SilentlyContinue
        $filesTarget = Join-Path $pluginsDir 'NetGuardFilesPlugin.dll'
        Copy-Item -LiteralPath $filesDll -Destination $filesTarget -Force
        Assert-Copied -Source $filesDll -Target $filesTarget
        & netsh.exe advfirewall firewall delete rule name="NetGuardFiles-TCP" | Out-Null
        & netsh.exe advfirewall firewall add rule name="NetGuardFiles-TCP" dir=in action=allow protocol=TCP localport=$FilesPort remoteip=localsubnet profile=any | Out-Null
        Write-Host "Установлена передача файлов, порт TCP $FilesPort открыт для локальной сети." -ForegroundColor Green
    }

    if ($installLock) {
        Unblock-File -LiteralPath $lockDll -ErrorAction SilentlyContinue
        $lockTarget = Join-Path $pluginsDir 'NetGuardMasterLockPlugin.dll'
        Copy-Item -LiteralPath $lockDll -Destination $lockTarget -Force
        Assert-Copied -Source $lockDll -Target $lockTarget
        Write-Host "Установлен пароль на Veyon Master. Задайте его в конфигураторе." -ForegroundColor Green
    }
}
catch {
    Write-Host "ОШИБКА установки: $($_.Exception.Message)" -ForegroundColor Red
    Write-Host "Закройте Veyon Master, Configurator и сеансы учеников (или перезагрузите ПК) и повторите."
    Read-Host 'Нажмите Enter для выхода'
    throw
}
finally {
    if ($service) {
        Write-Host "Запускаю VeyonService..."
        Start-Service -Name VeyonService -ErrorAction SilentlyContinue
    }
}

$cli = Join-Path $VeyonDir 'veyon-cli.exe'
if (Test-Path -LiteralPath $cli) {
    Start-Sleep -Milliseconds 500
    $output = & $cli plugin show 2>&1 | Out-String
    foreach ($name in @('NetGuard', 'NetGuardFiles', 'NetGuardMasterLock')) {
        if ($output -match $name) {
            Write-Host "Проверка: $name виден Veyon." -ForegroundColor Green
        }
    }
}

Write-Host ""
Write-Host "Готово. Запустите Veyon Master и Veyon Configurator заново." -ForegroundColor Green
Write-Host "Настройки плагинов находятся в конфигураторе."
if ($installLock) {
    Write-Host "Пароль Veyon Master задаётся на странице «Пароль Veyon Master»."
}
