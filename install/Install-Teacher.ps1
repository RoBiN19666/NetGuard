[CmdletBinding()]
param(
    [string]$Token = '',
    [string]$SourceDir = $PSScriptRoot,
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'NetGuard'),
    [string]$KnownHost = '',
    [switch]$NoShortcut,
    [switch]$NoStart,
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'

function Resolve-Token {
    param([string]$ExplicitToken, [string]$Directory)

    if (-not [string]::IsNullOrWhiteSpace($ExplicitToken)) {
        return $ExplicitToken.Trim()
    }

    $tokenFile = Join-Path $Directory 'token.txt'
    if (Test-Path -LiteralPath $tokenFile) {
        return (Get-Content -LiteralPath $tokenFile -Raw).Trim()
    }

    $serviceConfig = Join-Path $env:ProgramData 'NetGuard\config.json'
    if (Test-Path -LiteralPath $serviceConfig) {
        try {
            return (Get-Content -LiteralPath $serviceConfig -Raw | ConvertFrom-Json).Token
        }
        catch {
            return ''
        }
    }

    return ''
}

Write-Host "=== Установка консоли учителя NetGuard ===" -ForegroundColor Cyan
Write-Host "Каталог: $InstallDir"

$files = @('NetGuardConsole.exe', 'NetGuard.Common.dll')
foreach ($file in $files) {
    if (-not (Test-Path -LiteralPath (Join-Path $SourceDir $file))) {
        throw "В папке $SourceDir не найден файл $file."
    }
}

$resolvedToken = Resolve-Token -ExplicitToken $Token -Directory $SourceDir
if ([string]::IsNullOrWhiteSpace($resolvedToken)) {
    Write-Warning "Токен не найден. Укажите его вручную: -Token <токен> или положите token.txt рядом со скриптом."
}

if ($DryRun) {
    Write-Host "[dry-run] Файлы найдены, токен: $(if ($resolvedToken) { 'есть' } else { 'НЕТ' })."
    Write-Host "[dry-run] Изменения не вносились."
    exit 0
}

if (-not (Test-Path -LiteralPath $InstallDir)) {
    New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null
}

foreach ($file in $files) {
    Copy-Item -LiteralPath (Join-Path $SourceDir $file) -Destination (Join-Path $InstallDir $file) -Force
}

# Конфигурация консоли в профиле текущего пользователя.
$configDir = Join-Path $env:APPDATA 'NetGuard'
if (-not (Test-Path -LiteralPath $configDir)) {
    New-Item -ItemType Directory -Path $configDir -Force | Out-Null
}

$configPath = Join-Path $configDir 'console.json'
$existing = $null
if (Test-Path -LiteralPath $configPath) {
    try {
        $existing = Get-Content -LiteralPath $configPath -Raw | ConvertFrom-Json
    }
    catch {
        $existing = $null
    }
}

$knownHosts = New-Object System.Collections.ArrayList
if ($existing -and $existing.KnownHosts) {
    foreach ($hostEntry in $existing.KnownHosts) {
        if (-not [string]::IsNullOrWhiteSpace($hostEntry)) {
            [void]$knownHosts.Add([string]$hostEntry)
        }
    }
}

if (-not [string]::IsNullOrWhiteSpace($KnownHost) -and -not $knownHosts.Contains($KnownHost)) {
    [void]$knownHosts.Add($KnownHost)
}

$consoleConfig = [ordered]@{
    Token               = if ($existing -and $existing.Token -and [string]::IsNullOrWhiteSpace($resolvedToken)) { $existing.Token } else { $resolvedToken }
    ControlPort         = if ($existing -and $existing.ControlPort) { [int]$existing.ControlPort } else { 47002 }
    DiscoveryPort       = if ($existing -and $existing.DiscoveryPort) { [int]$existing.DiscoveryPort } else { 47001 }
    ScanIntervalSeconds = if ($existing -and $existing.ScanIntervalSeconds) { [int]$existing.ScanIntervalSeconds } else { 5 }
    KnownHosts          = @($knownHosts)
    MinimizeToTray      = if ($existing -and $null -ne $existing.MinimizeToTray) { [bool]$existing.MinimizeToTray } else { $true }
}

$json = $consoleConfig | ConvertTo-Json -Depth 5
[System.IO.File]::WriteAllText($configPath, $json, (New-Object System.Text.UTF8Encoding($false)))

if (-not $NoShortcut) {
    try {
        $shell = New-Object -ComObject WScript.Shell
        $desktop = [Environment]::GetFolderPath('Desktop')
        $shortcutPath = Join-Path $desktop 'NetGuard — управление интернетом.lnk'
        $shortcut = $shell.CreateShortcut($shortcutPath)
        $shortcut.TargetPath = Join-Path $InstallDir 'NetGuardConsole.exe'
        $shortcut.WorkingDirectory = $InstallDir
        $shortcut.Description = 'NetGuard — отключение интернета на ученических ПК'
        $shortcut.IconLocation = "$env:SystemRoot\System32\shell32.dll,77"
        $shortcut.Save()
        Write-Host "Ярлык создан: $shortcutPath" -ForegroundColor Green
    }
    catch {
        Write-Warning "Не удалось создать ярлык: $($_.Exception.Message)"
    }
}

if (-not $NoStart) {
    Start-Process -FilePath (Join-Path $InstallDir 'NetGuardConsole.exe')
}

Write-Host ""
Write-Host "Готово. Консоль установлена." -ForegroundColor Green
Write-Host "Токен сохранён в $configPath"
Write-Host "Если токена нет — запустите консоль и укажите его в «Настройках»."
