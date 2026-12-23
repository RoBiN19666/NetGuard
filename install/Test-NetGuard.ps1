[CmdletBinding()]
param(
    [string]$InstallDir = 'C:\NetGuard',
    [string]$DataDir = 'C:\ProgramData\NetGuard'
)

$ErrorActionPreference = 'Stop'

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Запустите проверку от имени администратора.'
}

function Test-TcpPort {
    param([string]$HostName, [int]$Port, [int]$TimeoutMs = 1500)

    $client = New-Object System.Net.Sockets.TcpClient
    try {
        $result = $client.BeginConnect($HostName, $Port, $null, $null)
        if (-not $result.AsyncWaitHandle.WaitOne($TimeoutMs)) {
            return $false
        }

        $client.EndConnect($result)
        return $true
    }
    catch {
        return $false
    }
    finally {
        $client.Close()
    }
}

function Test-Internet {
    $checks = @(
        @{ Host = '8.8.8.8'; Port = 53 },
        @{ Host = '1.1.1.1'; Port = 443 },
        @{ Host = '93.184.216.34'; Port = 80 }
    )

    foreach ($check in $checks) {
        if (Test-TcpPort -HostName $check.Host -Port $check.Port) {
            return $true
        }
    }

    return $false
}

function Get-NetGuardState {
    $path = Join-Path $DataDir 'state.json'
    if (-not (Test-Path -LiteralPath $path)) {
        return $null
    }

    try {
        return Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
    }
    catch {
        return $null
    }
}

$service = Get-Service -Name NetGuard -ErrorAction SilentlyContinue
if (-not $service) {
    Write-Host 'Служба NetGuard не установлена на этом компьютере. Сначала запустите Install-NetGuard.ps1.' -ForegroundColor Red
    exit 2
}

$cli = Join-Path $InstallDir 'NetGuardCli.exe'
if (-not (Test-Path -LiteralPath $cli)) {
    Write-Host "Не найден $cli" -ForegroundColor Red
    exit 2
}

$configPath = Join-Path $DataDir 'config.json'
$token = ''
if (Test-Path -LiteralPath $configPath) {
    $token = (Get-Content -LiteralPath $configPath -Raw | ConvertFrom-Json).Token
}

$state = Get-NetGuardState
if ($state -and $state.Blocked) {
    Write-Host 'Интернет уже заблокирован. Сначала включите его (кнопкой в Veyon или через консоль учителя), затем повторите проверку.' -ForegroundColor Yellow
    exit 3
}

$gateway = $null
try {
    $route = Get-NetRoute -DestinationPrefix '0.0.0.0/0' -ErrorAction SilentlyContinue |
        Where-Object { $_.NextHop -ne '0.0.0.0' } |
        Select-Object -First 1
    if ($route) {
        $gateway = $route.NextHop
    }
}
catch {
    $gateway = $null
}

$internetBefore = Test-Internet
if (-not $internetBefore) {
    Write-Warning 'До проверки интернет уже недоступен. Результат проверки блокировки может быть некорректным.'
}

Write-Host ''
Write-Host 'Блокирую интернет через NetGuard...' -ForegroundColor Cyan
& $cli off | Out-Null
Start-Sleep -Seconds 2

$blockedState = Get-NetGuardState
$blocked = $blockedState -and $blockedState.Blocked
$internetDuring = Test-Internet
$lanReachable = $false
if ($gateway) {
    $lanReachable = Test-Connection -ComputerName $gateway -Count 1 -Quiet -ErrorAction SilentlyContinue
}

$rules = @(Get-NetFirewallRule -DisplayName 'NetGuard-Block-Internet-*' -ErrorAction SilentlyContinue)

Write-Host 'Проверяю включение интернета...' -ForegroundColor Cyan
& $cli on $token | Out-Null
Start-Sleep -Seconds 2

$stateAfter = Get-NetGuardState
$unblocked = $stateAfter -and (-not $stateAfter.Blocked)
$internetAfter = Test-Internet

$ruleCount = $rules.Count
$passed = $true

Write-Host ''
Write-Host '=== Результат ===' -ForegroundColor Cyan
if ($blocked) { Write-Host '[ OK ] Состояние службы: интернет заблокирован' -ForegroundColor Green } else { Write-Host '[FAIL] Состояние службы не переключилось в «заблокировано»' -ForegroundColor Red; $passed = $false }
if ($ruleCount -ge 2) { Write-Host "[ OK ] Правила брандмауэра созданы: $ruleCount" -ForegroundColor Green } else { Write-Host "[FAIL] Правил брандмауэра: $ruleCount (ожидалось 2)" -ForegroundColor Red; $passed = $false }
if ($internetBefore -and $internetDuring) { Write-Host '[FAIL] Интернет остался доступен при блокировке' -ForegroundColor Red; $passed = $false } elseif ($internetBefore) { Write-Host '[ OK ] Интернет действительно недоступен при блокировке' -ForegroundColor Green } else { Write-Host '[ ?? ] Интернет не был доступен ещё до проверки' -ForegroundColor Yellow }
if ($lanReachable) { Write-Host "[ OK ] Локальная сеть доступна (шлюз $gateway)" -ForegroundColor Green } elseif ($gateway) { Write-Host "[ ?? ] Шлюз $gateway не ответил на ping (иногда это нормально)" -ForegroundColor Yellow }
if ($unblocked) { Write-Host '[ OK ] Состояние службы: интернет включён' -ForegroundColor Green } else { Write-Host '[FAIL] Не удалось вернуть состояние «включено»' -ForegroundColor Red; $passed = $false }
if ($internetAfter) { Write-Host '[ OK ] Интернет восстановлен' -ForegroundColor Green } else { Write-Host '[FAIL] Интернет не восстановился' -ForegroundColor Red; $passed = $false }

Write-Host ''
if ($passed) {
    Write-Host 'Проверка пройдена.' -ForegroundColor Green
    exit 0
}

Write-Host 'Проверка не пройдена. Смотрите журнал: ' -NoNewline -ForegroundColor Red
Write-Host (Join-Path $DataDir 'logs\netguard.log')
exit 1
