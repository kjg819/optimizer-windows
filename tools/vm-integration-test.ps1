param(
    [string]$Exe = "artifacts\Optimizer-v2.0.0.exe",
    [string]$Report = "artifacts\vm-integration-self-test.txt"
)

$ErrorActionPreference = "Stop"

$principal = New-Object Security.Principal.WindowsPrincipal(
    [Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw "관리자 권한으로 실행해야 합니다."
}

if (-not (Test-Path $Exe)) {
    throw "실행 파일을 찾을 수 없습니다: $Exe"
}

$ids = @(
    "power.highperf",
    "power.coreparking",
    "power.minproc",
    "power.pcieaspm",
    "power.usbsuspend",
    "power.diskidle",
    "net.nagle",
    "svc.sysmain",
    "svc.diagtrack",
    "svc.wsearch"
) -join ","

Write-Host "확장 자가 점검: $ids"
$process = Start-Process -FilePath $Exe `
    -ArgumentList "--self-test=$Report --self-test-ids=$ids --self-test-admin" `
    -Wait -PassThru

if (Test-Path $Report) {
    Get-Content $Report -Encoding UTF8
}

if ($process.ExitCode -ne 0) {
    throw "확장 자가 점검 실패 (exit $($process.ExitCode))"
}

Write-Host "복원 지점 읽기 검증"
try {
    Get-ComputerRestorePoint | Select-Object -First 3 | Format-Table -AutoSize
}
catch {
    Write-Warning "복원 지점 조회 실패(시스템 보호가 꺼져 있을 수 있음): $($_.Exception.Message)"
}

Write-Host "VM 통합 테스트: PASS"
