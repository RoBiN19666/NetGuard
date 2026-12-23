[CmdletBinding()]
param(
    [string]$VeyonDir = '',
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'

function Assert-Administrator {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'Запустите скрипт от имени администратора.'
    }
}

function Find-VeyonDirectory {
    param([string]$Explicit)

    if (-not [string]::IsNullOrWhiteSpace($Explicit) -and
        (Test-Path -LiteralPath (Join-Path $Explicit 'veyon-core.dll'))) {
        return (Resolve-Path -LiteralPath $Explicit).Path
    }

    $candidates = @(
        (Join-Path $env:ProgramFiles 'Veyon'),
        (Join-Path ${env:ProgramFiles(x86)} 'Veyon')
    )

    foreach ($candidate in $candidates) {
        if (Test-Path -LiteralPath (Join-Path $candidate 'veyon-core.dll')) {
            return (Resolve-Path -LiteralPath $candidate).Path
        }
    }

    throw 'Не удалось найти каталог установки Veyon.'
}

$VeyonDir = Find-VeyonDirectory -Explicit $VeyonDir
$target = Join-Path $VeyonDir 'plugins\NetGuardVeyonPlugin.dll'

if ($DryRun) {
    Write-Host "[dry-run] Будет удалён файл: $target"
    exit 0
}

Assert-Administrator

$service = Get-Service -Name VeyonService -ErrorAction SilentlyContinue
$serviceWasRunning = $service -and $service.Status -eq 'Running'

if ($serviceWasRunning) {
    Stop-Service -Name VeyonService -Force
    (Get-Service -Name VeyonService).WaitForStatus('Stopped', [TimeSpan]::FromSeconds(20))
}

Get-Process -Name 'veyon-master' -ErrorAction SilentlyContinue | Stop-Process -Force

if (Test-Path -LiteralPath $target) {
    Remove-Item -LiteralPath $target -Force
    Write-Host "Плагин удалён: $target" -ForegroundColor Green
}
else {
    Write-Host "Плагин не найден: $target"
}

if ($service) {
    Start-Service -Name VeyonService
    (Get-Service -Name VeyonService).WaitForStatus('Running', [TimeSpan]::FromSeconds(20))
}

Write-Host "Готово. Запустите Veyon Master заново."
