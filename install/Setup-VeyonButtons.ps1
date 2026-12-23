[CmdletBinding()]
param(
    [string]$Token = '',
    [string]$VeyonCli = '',
    [string]$InstallDir = 'C:\NetGuard',
    [string]$TokenFile = '',
    [switch]$Remove,
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'

function Assert-Administrator {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'Настройка кнопок Veyon изменяет общесистемную конфигурацию. Запустите скрипт от имени администратора.'
    }
}

function Quote-Argument {
    param([string]$Value)

    if ($Value -notmatch '[\s"]') {
        return $Value
    }

    $builder = New-Object System.Text.StringBuilder
    [void]$builder.Append('"')
    $backslashes = 0

    foreach ($character in $Value.ToCharArray()) {
        if ($character -eq '\') {
            $backslashes++
            continue
        }

        if ($character -eq '"') {
            [void]$builder.Append('\' * ($backslashes * 2 + 1))
            [void]$builder.Append('"')
            $backslashes = 0
            continue
        }

        if ($backslashes -gt 0) {
            [void]$builder.Append('\' * $backslashes)
            $backslashes = 0
        }

        [void]$builder.Append($character)
    }

    if ($backslashes -gt 0) {
        [void]$builder.Append('\' * ($backslashes * 2))
    }

    [void]$builder.Append('"')
    return $builder.ToString()
}

function Invoke-VeyonCli {
    param([string]$Cli, [string]$Arguments)

    $startInfo = New-Object System.Diagnostics.ProcessStartInfo
    $startInfo.FileName = $Cli
    $startInfo.Arguments = $Arguments
    $startInfo.UseShellExecute = $false
    $startInfo.CreateNoWindow = $true
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    $startInfo.StandardOutputEncoding = [System.Text.Encoding]::UTF8
    $startInfo.StandardErrorEncoding = [System.Text.Encoding]::UTF8

    $process = [System.Diagnostics.Process]::Start($startInfo)
    $stdout = $process.StandardOutput.ReadToEnd()
    $stderr = $process.StandardError.ReadToEnd()
    $process.WaitForExit()

    return [pscustomobject]@{
        ExitCode = $process.ExitCode
        StdOut   = $stdout
        StdErr   = $stderr
    }
}

function Find-VeyonCli {
    param([string]$Explicit)

    if (-not [string]::IsNullOrWhiteSpace($Explicit)) {
        if (-not (Test-Path -LiteralPath $Explicit)) {
            throw "Не найден veyon-cli.exe: $Explicit"
        }

        return (Resolve-Path -LiteralPath $Explicit).Path
    }

    $candidates = @(
        (Join-Path $env:ProgramFiles 'Veyon\veyon-cli.exe'),
        (Join-Path ${env:ProgramFiles(x86)} 'Veyon\veyon-cli.exe')
    )

    foreach ($candidate in $candidates) {
        if (Test-Path -LiteralPath $candidate) {
            return $candidate
        }
    }

    $uninstall = Get-ItemProperty 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue |
        Where-Object { $_.DisplayName -like 'Veyon*' -and $_.InstallLocation } |
        Select-Object -First 1

    if ($uninstall) {
        $candidate = Join-Path $uninstall.InstallLocation 'veyon-cli.exe'
        if (Test-Path -LiteralPath $candidate) {
            return $candidate
        }
    }

    throw 'Не удалось найти veyon-cli.exe. Укажите путь вручную: -VeyonCli "C:\Program Files\Veyon\veyon-cli.exe"'
}

function Read-Token {
    param([string]$Explicit, [string]$File)

    if (-not [string]::IsNullOrWhiteSpace($Explicit)) {
        return $Explicit.Trim()
    }

    if ([string]::IsNullOrWhiteSpace($File)) {
        $File = Join-Path $PSScriptRoot 'token.txt'
    }

    if (Test-Path -LiteralPath $File) {
        $value = (Get-Content -LiteralPath $File -Raw).Trim()
        if (-not [string]::IsNullOrWhiteSpace($value)) {
            return $value
        }
    }

    $serviceConfig = Join-Path $env:ProgramData 'NetGuard\config.json'
    if (Test-Path -LiteralPath $serviceConfig) {
        try {
            $value = (Get-Content -LiteralPath $serviceConfig -Raw | ConvertFrom-Json).Token
            if (-not [string]::IsNullOrWhiteSpace($value)) {
                return $value
            }
        }
        catch {
            # ignore
        }
    }

    return ''
}

if (-not $DryRun) {
    Assert-Administrator
}

$cli = Find-VeyonCli -Explicit $VeyonCli
Write-Host "Veyon CLI: $cli" -ForegroundColor Cyan

$resolvedToken = Read-Token -Explicit $Token -File $TokenFile

if (-not $Remove -and [string]::IsNullOrWhiteSpace($resolvedToken)) {
    Write-Host ""
    $secure = Read-Host "Введите токен NetGuard (из файла token.txt)" -AsSecureString
    $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try {
        $resolvedToken = [Runtime.InteropServices.Marshal]::PtrToStringAuto($bstr)
    }
    finally {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr)
    }

    if ([string]::IsNullOrWhiteSpace($resolvedToken)) {
        throw 'Токен не задан.'
    }
}

$current = Invoke-VeyonCli -Cli $cli -Arguments 'config get DesktopServices/PredefinedApplications'
$currentText = $current.StdOut.Trim()

$entries = @()
if (-not [string]::IsNullOrWhiteSpace($currentText) -and $currentText.StartsWith('[')) {
    try {
        $parsed = $currentText | ConvertFrom-Json
        $entries = @($parsed)
    }
    catch {
        Write-Warning "Текущий список приложений Veyon не удалось разобрать: $($_.Exception.Message)"
        $entries = @()
    }
}

Write-Host "Текущих записей в списке приложений Veyon: $($entries.Count)"

$kept = @()
$removed = 0
foreach ($entry in $entries) {
    $name = [string]$entry.Name
    $path = [string]$entry.Path

    if ($Remove) {
        if ($path -match 'NetGuardCli' -or $name -in @('Выключить интернет', 'Включить интернет')) {
            $removed++
            continue
        }
    }
    else {
        if ($path -match 'NetGuardCli') {
            $removed++
            continue
        }

        if ($name -in @('Выключить интернет', 'Включить интернет')) {
            $removed++
            continue
        }
    }

    $kept += $entry
}

if ($Remove) {
    $newEntries = @($kept)
    Write-Host "Удаляю записи NetGuard: $removed"
}
else {
    $exe = Join-Path $InstallDir 'NetGuardCli.exe'
    if ($exe -match '\s') {
        $exe = '"' + $exe + '"'
    }

    $newEntries = @($kept) + @(
        [pscustomobject]@{
            Name = 'Выключить интернет'
            Path = "$exe off"
            Type = 1
            Uid  = '{3f0f1a2e-6f5b-4c7e-9d2a-1b8c4e6f7a01}'
        },
        [pscustomobject]@{
            Name = 'Включить интернет'
            Path = "$exe on $resolvedToken"
            Type = 1
            Uid  = '{3f0f1a2e-6f5b-4c7e-9d2a-1b8c4e6f7a02}'
        }
    )

    Write-Host "Добавляю кнопки NetGuard (заменено старых записей: $removed)"
}

$json = ConvertTo-Json -InputObject @($newEntries) -Compress -Depth 5

if ($DryRun) {
    Write-Host ""
    Write-Host "Результирующий JSON:" -ForegroundColor Yellow
    Write-Host $json
    Write-Host ""
    Write-Host "[dry-run] Конфигурация Veyon не изменялась."
    exit 0
}

if (-not [string]::IsNullOrWhiteSpace($currentText)) {
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
    $backupPath = Join-Path $PSScriptRoot "veyon-buttons-backup-$stamp.json"
    try {
        [System.IO.File]::WriteAllText($backupPath, $currentText, (New-Object System.Text.UTF8Encoding($false)))
        Write-Host "Резервная копия: $backupPath" -ForegroundColor DarkGray
    }
    catch {
        Write-Warning "Не удалось сохранить резервную копию: $($_.Exception.Message)"
    }
}

$arguments = 'config set DesktopServices/PredefinedApplications ' + (Quote-Argument $json) + ' json'
$setResult = Invoke-VeyonCli -Cli $cli -Arguments $arguments

if ($setResult.ExitCode -ne 0) {
    throw "veyon-cli не смог записать настройки (код $($setResult.ExitCode)): $($setResult.StdOut) $($setResult.StdErr)"
}

$verify = Invoke-VeyonCli -Cli $cli -Arguments 'config get DesktopServices/PredefinedApplications'
$verifyText = $verify.StdOut.Trim()
$verifyEntries = @()
if ($verifyText.StartsWith('[')) {
    try {
        $verifyParsed = $verifyText | ConvertFrom-Json
        $verifyEntries = @($verifyParsed)
    }
    catch {
        $verifyEntries = @()
    }
}

$netGuardEntries = @($verifyEntries | Where-Object { ([string]$_.Path) -match 'NetGuardCli' })
if ($netGuardEntries.Count -eq 2) {
    Write-Host ""
    Write-Host "Готово: кнопки NetGuard добавлены в Veyon." -ForegroundColor Green
    Write-Host "Перезапустите Veyon Master, чтобы кнопки появились в меню «Запустить приложение»."
}
else {
    Write-Warning "Проверка не нашла обе кнопки NetGuard. Откройте Veyon Configurator и проверьте список приложений вручную."
}
