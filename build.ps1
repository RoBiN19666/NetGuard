[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [string]$OutputDir = (Join-Path $PSScriptRoot 'dist')
)

$ErrorActionPreference = 'Stop'

$projects = @(
    @{ Path = 'src\NetGuard.Service\NetGuard.Service.csproj'; Output = 'NetGuardService.exe' },
    @{ Path = 'src\NetGuard.Cli\NetGuard.Cli.csproj'; Output = 'NetGuardCli.exe' },
    @{ Path = 'src\NetGuard.Console\NetGuard.Console.csproj'; Output = 'NetGuardConsole.exe' }
)

Write-Host "=== Сборка NetGuard ===" -ForegroundColor Cyan
Push-Location $PSScriptRoot
try {
    foreach ($project in $projects) {
        Write-Host "Сборка $($project.Path)..."
        & dotnet build $project.Path -c $Configuration --nologo -v q
        if ($LASTEXITCODE -ne 0) {
            throw "Сборка не удалась: $($project.Path)"
        }
    }

    Write-Host "Сборка графического установщика..."
    & dotnet build 'src\NetGuard.Installer\NetGuard.Installer.csproj' -c $Configuration --nologo -v q
    if ($LASTEXITCODE -ne 0) {
        throw 'Сборка не удалась: src\NetGuard.Installer\NetGuard.Installer.csproj'
    }

    $installerExe = Join-Path $PSScriptRoot "src\NetGuard.Installer\bin\$Configuration\net48\NetGuardInstaller.exe"
    if (-not (Test-Path -LiteralPath $installerExe)) {
        throw "Не найден установщик: $installerExe"
    }
    Copy-Item -LiteralPath $installerExe -Destination (Join-Path $PSScriptRoot 'NetGuardInstaller.exe') -Force

    if (Test-Path -LiteralPath $OutputDir) {
        Remove-Item -LiteralPath $OutputDir -Recurse -Force
    }

    New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'NetGuardInstaller.exe') -Destination (Join-Path $OutputDir 'NetGuardInstaller.exe') -Force

    $binDirs = @(
        (Join-Path $PSScriptRoot "src\NetGuard.Service\bin\$Configuration\net48"),
        (Join-Path $PSScriptRoot "src\NetGuard.Cli\bin\$Configuration\net48"),
        (Join-Path $PSScriptRoot "src\NetGuard.Console\bin\$Configuration\net48")
    )

    $binaries = @('NetGuardService.exe', 'NetGuardCli.exe', 'NetGuardConsole.exe', 'NetGuard.Common.dll')
    foreach ($binary in $binaries) {
        $source = $null
        foreach ($dir in $binDirs) {
            $candidate = Join-Path $dir $binary
            if (Test-Path -LiteralPath $candidate) {
                $source = $candidate
                break
            }
        }

        if (-not $source) {
            throw "Не найден результат сборки: $binary"
        }

        Copy-Item -LiteralPath $source -Destination (Join-Path $OutputDir $binary) -Force
    }

    Copy-Item -Path (Join-Path $PSScriptRoot 'install\*.ps1') -Destination $OutputDir -Force
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Install-NetGuardAll.ps1') -Destination $OutputDir -Force
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Install-NetGuardAll.cmd') -Destination $OutputDir -Force
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Install-NetGuardAll-MasterLock.cmd') -Destination $OutputDir -Force
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Check-NetGuard.ps1') -Destination $OutputDir -Force
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'README.md') -Destination $OutputDir -Force

    $docsDir = Join-Path $PSScriptRoot 'docs'
    if (Test-Path -LiteralPath $docsDir) {
        Copy-Item -LiteralPath $docsDir -Destination (Join-Path $OutputDir 'docs') -Recurse -Force
    }

    $pluginDir = Join-Path $PSScriptRoot 'plugin'
    if (Test-Path -LiteralPath $pluginDir) {
        Copy-Item -LiteralPath $pluginDir -Destination (Join-Path $OutputDir 'plugin') -Recurse -Force
    }

    $filesPluginDir = Join-Path $PSScriptRoot 'plugin-files'
    if (Test-Path -LiteralPath $filesPluginDir) {
        Copy-Item -LiteralPath $filesPluginDir -Destination (Join-Path $OutputDir 'plugin-files') -Recurse -Force
    }

    $masterLockDir = Join-Path $PSScriptRoot 'plugin-masterlock'
    if (Test-Path -LiteralPath $masterLockDir) {
        Copy-Item -LiteralPath $masterLockDir -Destination (Join-Path $OutputDir 'plugin-masterlock') -Recurse -Force
    }

    Write-Host ""
    Write-Host "Готово: $OutputDir" -ForegroundColor Green
    foreach ($item in Get-ChildItem -LiteralPath $OutputDir) {
        Write-Host ("  {0,-26} {1,10}" -f $item.Name, $item.Length)
    }

    Write-Host "Архивы не создаются: все плагины и установщик Veyon встроены в NetGuardInstaller.exe." -ForegroundColor DarkGray
}
finally {
    Pop-Location
}
