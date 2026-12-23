[CmdletBinding()]
param(
    [string]$VeyonDir = '',
    [string]$PluginDll = '',
    [string]$Password = '',
    [switch]$ResetPassword,
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'
$RegistryPath = 'HKLM:\SOFTWARE\NetGuard'
$ValueName = 'MasterPassword'

function Assert-Administrator {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'Для установки плагина и записи пароля в HKLM нужны права администратора.'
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

function New-MasterPasswordHash {
    param([string]$PlainPassword)

    if (-not ([System.Management.Automation.PSTypeName]'NetGuardMasterLockHash').Type) {
        Add-Type -TypeDefinition @'
using System;
using System.Security.Cryptography;
using System.Text;

public static class NetGuardMasterLockHash
{
    public static string Encode(string password)
    {
        byte[] salt = new byte[16];
        using (var rng = RandomNumberGenerator.Create())
        {
            rng.GetBytes(salt);
        }

        byte[] passwordBytes = Encoding.UTF8.GetBytes(password);
        byte[] value = new byte[salt.Length + passwordBytes.Length];
        Buffer.BlockCopy(salt, 0, value, 0, salt.Length);
        Buffer.BlockCopy(passwordBytes, 0, value, salt.Length, passwordBytes.Length);

        using (var sha = SHA256.Create())
        {
            for (int i = 0; i < 100000; ++i)
            {
                byte[] input = new byte[value.Length + salt.Length];
                Buffer.BlockCopy(value, 0, input, 0, value.Length);
                Buffer.BlockCopy(salt, 0, input, value.Length, salt.Length);
                value = sha.ComputeHash(input);
            }
        }

        return ToHex(salt) + ":" + ToHex(value);
    }

    private static string ToHex(byte[] bytes)
    {
        return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
    }
}
'@
    }

    return [NetGuardMasterLockHash]::Encode($PlainPassword)
}

$VeyonDir = Find-VeyonDirectory -Explicit $VeyonDir
if ([string]::IsNullOrWhiteSpace($PluginDll)) {
    $PluginDll = Join-Path $PSScriptRoot 'NetGuardMasterLockPlugin.dll'
}
if (-not (Test-Path -LiteralPath $PluginDll)) {
    throw "Не найден файл плагина: $PluginDll"
}

$coreVersion = (Get-Item (Join-Path $VeyonDir 'veyon-core.dll')).VersionInfo.FileVersion
$pluginTarget = Join-Path $VeyonDir 'plugins\NetGuardMasterLockPlugin.dll'

Write-Host "Veyon: $VeyonDir (версия $coreVersion)" -ForegroundColor Cyan
Write-Host "Плагин: $PluginDll"

if ($coreVersion -notlike '4.9.*') {
    Write-Warning "Плагин собран для Veyon 4.9.7 (Qt 6.8.3). Для версии $coreVersion возможна несовместимость."
}

if ($DryRun) {
    Write-Host ""
    Write-Host "[dry-run] Плагин будет скопирован в: $pluginTarget" -ForegroundColor Yellow
    if ($ResetPassword) {
        Write-Host "[dry-run] Пароль будет сброшен (значение $ValueName удалено)."
    }
    elseif (-not [string]::IsNullOrWhiteSpace($Password)) {
        Write-Host "[dry-run] Пароль будет установлен в HKLM\SOFTWARE\NetGuard\$ValueName."
    }
    else {
        Write-Host "[dry-run] Пароль не задан: при первом запуске Veyon Master попросит его создать (нужен запуск от администратора)."
    }
    Write-Host "[dry-run] Плагин ставится только на ПК, где установлен Veyon Master."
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
Get-Process -Name 'veyon-configurator' -ErrorAction SilentlyContinue | Stop-Process -Force

try {
    Copy-Item -LiteralPath $PluginDll -Destination $pluginTarget -Force
    Write-Host "Плагин скопирован: $pluginTarget" -ForegroundColor Green

    if (-not (Test-Path -LiteralPath $RegistryPath)) {
        New-Item -Path $RegistryPath -Force | Out-Null
    }

    if ($ResetPassword) {
        Remove-ItemProperty -Path $RegistryPath -Name $ValueName -ErrorAction SilentlyContinue
        Remove-ItemProperty -Path $RegistryPath -Name 'MasterPasswordEnabled' -ErrorAction SilentlyContinue
        Remove-ItemProperty -Path $RegistryPath -Name 'MasterPasswordMaxAttempts' -ErrorAction SilentlyContinue
        Write-Host "Пароль сброшен. При следующем запуске Veyon Master задайте новый." -ForegroundColor Yellow
    }
    elseif (-not [string]::IsNullOrWhiteSpace($Password)) {
        if ($Password.Length -lt 4) {
            throw 'Пароль должен быть не короче 4 символов.'
        }

        Write-Host "Сохраняю пароль..."
        $encoded = New-MasterPasswordHash -PlainPassword $Password
        Set-ItemProperty -Path $RegistryPath -Name $ValueName -Value $encoded -Type String
        Set-ItemProperty -Path $RegistryPath -Name 'MasterPasswordEnabled' -Value 1 -Type DWord
        Write-Host "Пароль установлен." -ForegroundColor Green
    }
    else {
        Write-Host "Пароль не задан: при первом запуске Veyon Master попросит его создать." -ForegroundColor Yellow
        Write-Host "Первый запуск должен выполнить администратор (запись в HKLM)."
    }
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
    if ($output -match 'NetGuardMasterLock') {
        Write-Host "Проверка: Veyon видит плагин NetGuardMasterLock." -ForegroundColor Green
    }
    else {
        Write-Warning "Veyon не показал NetGuardMasterLock в списке плагинов."
        Write-Warning ($output.Trim())
    }
}

Write-Host ""
Write-Host "Готово. Запустите Veyon Master." -ForegroundColor Green
