[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$QtDir,
    [Parameter(Mandatory = $true)][string]$MingwBin,
    [Parameter(Mandatory = $true)][string]$VeyonSource,
    [string]$VeyonInstall = 'C:\Program Files\Veyon',
    [string]$Output = (Join-Path $PSScriptRoot 'NetGuardFilesPlugin.dll')
)

$ErrorActionPreference = 'Continue'

function Assert-File([string]$Path, [string]$Description) {
    if (-not (Test-Path -LiteralPath $Path)) {
        throw "Не найден $Description`: $Path"
    }
}

Assert-File (Join-Path $QtDir 'bin\moc.exe') 'moc.exe'
Assert-File (Join-Path $QtDir 'bin\rcc.exe') 'rcc.exe'
Assert-File (Join-Path $QtDir 'lib\libQt6Core.a') 'Qt6Core import library'
Assert-File (Join-Path $MingwBin 'g++.exe') 'g++.exe'
Assert-File (Join-Path $MingwBin 'gendef.exe') 'gendef.exe'
Assert-File (Join-Path $MingwBin 'dlltool.exe') 'dlltool.exe'
Assert-File (Join-Path $VeyonInstall 'veyon-core.dll') 'veyon-core.dll'
Assert-File (Join-Path $VeyonSource 'core\src\Feature.h') 'исходники Veyon'

$work = Join-Path $env:TEMP ('netguard-veyon-build-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work -Force | Out-Null

try {
    $sourceDir = Join-Path $PSScriptRoot 'src'
    Copy-Item -Path (Join-Path $sourceDir '*') -Destination $work -Recurse -Force

    $env:PATH = (Join-Path $QtDir 'bin') + ';' + $MingwBin + ';' + $env:PATH

    # Import library for veyon-core.dll
    Push-Location $work
    try {
        & (Join-Path $MingwBin 'gendef.exe') (Join-Path $VeyonInstall 'veyon-core.dll') 2>$null | Out-Null
        if ($LASTEXITCODE -ne 0) {
            throw 'gendef не смог создать .def для veyon-core.dll'
        }

        & (Join-Path $MingwBin 'dlltool.exe') -d 'veyon-core.def' -l 'libveyon-core.a' 2>$null
        if ($LASTEXITCODE -ne 0) {
            throw 'dlltool не смог создать import-библиотеку veyon-core'
        }

        & (Join-Path $QtDir 'bin\moc.exe') 'NetGuardFilesPlugin.h' -o 'moc_NetGuardFilesPlugin.cpp' `
            "-I$VeyonSource\core\src" "-I$VeyonSource\core\src\Configuration" `
            "-I$QtDir\include" "-I$QtDir\include\QtCore" "-I$QtDir\include\QtGui" "-I$QtDir\include\QtWidgets" 2>$null
        if ($LASTEXITCODE -ne 0) {
            throw 'moc завершился с ошибкой'
        }

        & (Join-Path $QtDir 'bin\moc.exe') 'NetGuardFilesConfigurationPage.h' -o 'moc_NetGuardFilesConfigurationPage.cpp' `
            "-I$VeyonSource\core\src" "-I$VeyonSource\core\src\Configuration" `
            "-I$QtDir\include" "-I$QtDir\include\QtCore" "-I$QtDir\include\QtGui" "-I$QtDir\include\QtWidgets" 2>$null
        if ($LASTEXITCODE -ne 0) {
            throw 'moc страницы настроек завершился с ошибкой'
        }

        & (Join-Path $QtDir 'bin\rcc.exe') 'resources.qrc' -o 'qrc_resources.cpp' 2>$null
        if ($LASTEXITCODE -ne 0) {
            throw 'rcc завершился с ошибкой'
        }

        $compilerArguments = @(
            '-std=c++17', '-O2', '-shared',
            '-o', 'NetGuardFilesPlugin.dll',
            'NetGuardFilesPlugin.cpp', 'FileReceiver.cpp', 'FileTransferDialog.cpp',
            'NetGuardFilesSettings.cpp', 'NetGuardFilesConfigurationPage.cpp',
            'moc_NetGuardFilesPlugin.cpp', 'moc_NetGuardFilesConfigurationPage.cpp', 'qrc_resources.cpp',
            '-I.', "-I$VeyonSource\core\src", "-I$VeyonSource\core\src\Configuration",
            "-I$QtDir\include", "-I$QtDir\include\QtCore", "-I$QtDir\include\QtGui",
            "-I$QtDir\include\QtWidgets", "-I$QtDir\include\QtNetwork",
            '-DQT_NO_DEBUG', '-DQT_CORE_LIB', '-DQT_GUI_LIB', '-DQT_WIDGETS_LIB', '-DQT_NETWORK_LIB',
            '-DUNICODE', '-D_UNICODE',
            '-L.', '-lveyon-core',
            "-L$QtDir\lib", '-lQt6Widgets', '-lQt6Gui', '-lQt6Network', '-lQt6Core'
        )

        $compilerOutput = & (Join-Path $MingwBin 'g++.exe') @compilerArguments 2>&1
        if ($LASTEXITCODE -ne 0) {
            Write-Host ($compilerOutput | Out-String)
            throw 'g++ завершился с ошибкой'
        }

        Copy-Item -LiteralPath (Join-Path $work 'NetGuardFilesPlugin.dll') -Destination $Output -Force -ErrorAction Stop
        Write-Host "Собрано: $Output" -ForegroundColor Green
    }
    finally {
        Pop-Location
    }
}
finally {
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
