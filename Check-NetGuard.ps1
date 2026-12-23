[CmdletBinding()]
param(
    [string]$VeyonDir = ''
)

$ErrorActionPreference = 'Continue'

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

    throw 'Каталог Veyon не найден.'
}

$VeyonDir = Find-VeyonDirectory -Explicit $VeyonDir
$pluginsDir = Join-Path $VeyonDir 'plugins'

$expected = @{
    'NetGuardVeyonPlugin.dll'      = 156083
    'NetGuardFilesPlugin.dll'      = 291615
    'NetGuardMasterLockPlugin.dll' = 169750
}

Write-Host "=== NetGuard: проверка ===" -ForegroundColor Cyan
Write-Host "ПК: $env:COMPUTERNAME"
Write-Host "Veyon: $VeyonDir"
Write-Host "Версия Veyon: $((Get-Item (Join-Path $VeyonDir 'veyon-core.dll')).VersionInfo.FileVersion)"
Write-Host ""

Write-Host "--- DLL в plugins ---"
$found = @{}
foreach ($name in $expected.Keys) {
    $path = Join-Path $pluginsDir $name
    if (Test-Path -LiteralPath $path) {
        $item = Get-Item -LiteralPath $path
        $found[$name] = $true
        $status = if ($item.Length -eq $expected[$name]) { 'НОВАЯ' } else { 'СТАРАЯ / НЕ ТА' }
        Write-Host ("{0}  {1} байт  {2}  {3}" -f $name, $item.Length, $item.LastWriteTime, $status)
    }
    else {
        Write-Host ("{0}  ОТСУТСТВУЕТ" -f $name)
    }
}
Write-Host ""

Write-Host "--- Плагины в Veyon ---"
$pluginOutput = & (Join-Path $VeyonDir 'veyon-cli.exe') plugin show 2>&1 | Out-String
$pluginOutput -split "`r?`n" | Where-Object { $_ -match 'NetGuard|MasterLock' } | ForEach-Object { Write-Host $_ }

Write-Host ""
Write-Host "--- Функции в Veyon ---"
$featureOutput = & (Join-Path $VeyonDir 'veyon-cli.exe') feature show 2>&1 | Out-String
$featureOutput -split "`r?`n" | Where-Object { $_ -match 'NetGuard|Передать' } | ForEach-Object { Write-Host $_ }

Write-Host ""
Write-Host "--- Служба и процессы ---"
Get-Service -Name VeyonService -ErrorAction SilentlyContinue | ForEach-Object { Write-Host ("VeyonService: {0} ({1})" -f $_.Status, $_.StartType) }
Get-Process -Name 'veyon-master','veyon-configurator','veyon-service','veyon-server','veyon-worker' -ErrorAction SilentlyContinue |
    Select-Object Id, ProcessName |
    ForEach-Object { Write-Host ("{0}  {1}" -f $_.Id, $_.ProcessName) }

Write-Host ""
Write-Host "--- Брандмауэр: правила NetGuard ---"
try {
    Get-NetFirewallRule -DisplayName 'NetGuard*' -ErrorAction Stop |
        Select-Object DisplayName, Enabled, Direction, Action |
        Format-Table -AutoSize |
        Out-String |
        Write-Host
}
catch {
    Write-Host "Не удалось прочитать правила (запустите PowerShell от администратора)."
}

Write-Host ""
Write-Host "--- Состояние блокировки ---"
try {
    $state = Get-ItemProperty 'HKLM:\SOFTWARE\NetGuard' -Name Blocked -ErrorAction Stop
    Write-Host ("Blocked = {0}" -f $state.Blocked)
}
catch {
    Write-Host "Blocked: значение не найдено."
}

Write-Host ""
Write-Host "--- Профили брандмауэра Windows ---"
try {
    Get-NetFirewallProfile -ErrorAction Stop |
        Select-Object Name, Enabled |
        Format-Table -AutoSize |
        Out-String |
        Write-Host
}
catch {
    Write-Host "Не удалось прочитать профили брандмауэра."
}

Write-Host "--- Сторонний брандмауэр ---"
try {
    $firewalls = Get-CimInstance -Namespace root/SecurityCenter2 -ClassName FirewallProduct -ErrorAction Stop
    if ($firewalls) {
        $firewalls | Select-Object DisplayName, ProductState | Format-Table -AutoSize | Out-String | Write-Host
    }
    else {
        Write-Host "Сторонние брандмауэры не зарегистрированы."
    }
}
catch {
    Write-Host "Не удалось получить список брандмауэров."
}

Write-Host "--- Прокси ---"
& netsh.exe winhttp show proxy 2>&1 | Out-String | Write-Host
try {
    Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Internet Settings' -ErrorAction Stop |
        Select-Object ProxyEnable, ProxyServer, AutoConfigURL |
        Format-List |
        Out-String |
        Write-Host
}
catch {
    Write-Host "Не удалось прочитать настройки прокси пользователя."
}

Write-Host "--- Проверка внешнего доступа (1.1.1.1:443) ---"
if (Test-NetConnection 1.1.1.1 -Port 443 -InformationLevel Quiet -WarningAction SilentlyContinue) {
    Write-Host "Внешний IP доступен напрямую."
}
else {
    Write-Host "Внешний IP недоступен напрямую (это нормально, если блокировка работает)."
}

Write-Host ""
Write-Host "--- Порт приёма файлов 47010 ---"
try {
    $listener = Get-NetTCPConnection -State Listen -LocalPort 47010 -ErrorAction SilentlyContinue
    if ($listener) {
        Write-Host "Порт 47010 слушается."
    }
    else {
        Write-Host "Порт 47010 сейчас не слушается (он открывается только на время передачи)."
    }
}
catch {
    Write-Host "Не удалось проверить порт."
}

Write-Host ""
Write-Host "Подсказка:"
Write-Host "- Если DLL помечены СТАРАЯ/ОТСУТСТВУЕТ — новый архив не установлен."
Write-Host "- Если все DLL НОВЫЕ, но в Master нет кнопок — проверьте галочки на страницах конфигуратора и перезапустите Master."
Write-Host "- Если нет страниц в конфигураторе — DLL старые или конфигуратор не перезапущен."
