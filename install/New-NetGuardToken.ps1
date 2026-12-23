[CmdletBinding()]
param(
    [string]$Path = (Join-Path $PSScriptRoot 'token.txt'),
    [switch]$Force
)

$ErrorActionPreference = 'Stop'

if ((Test-Path -LiteralPath $Path) -and -not $Force) {
    Write-Host "Токен уже существует: $Path" -ForegroundColor Yellow
    Write-Host ("Токен: " + (Get-Content -LiteralPath $Path -Raw).Trim())
    exit 0
}

$bytes = New-Object byte[] 24
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
try {
    $rng.GetBytes($bytes)
}
finally {
    $rng.Dispose()
}

$token = ($bytes | ForEach-Object { $_.ToString('x2') }) -join ''
[System.IO.File]::WriteAllText($Path, $token, (New-Object System.Text.UTF8Encoding($false)))

Write-Host "Создан новый токен NetGuard." -ForegroundColor Green
Write-Host "Файл: $Path"
Write-Host "Токен: $token"
Write-Host ""
Write-Host "Передайте этот файл (token.txt) вместе с пакетом установки на все компьютеры."
