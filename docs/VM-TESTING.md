# VM 검증 체크리스트

실기에서 확인하기 어려운 것(관리자 삭제, 깨끗한 기본값에서의 적용·복원, 파괴적 정리)을
가상 Windows에서 확인하기 위한 절차서. 기준: v1.4.0 (트윅 63 · 검사 59 · 정리 37 · Windows 설정 18).

> 대원칙: **VM은 "값을 쓰고 지우는가"를 증명한다. "그래서 빨라지는가"는 증명하지 못한다.**

---

## 0. 이 VM으로 확인되는 것 / 안 되는 것

| 구분 | 항목 | VM |
|---|---|---|
| ✅ | 관리자 권한이 필요한 정리 10종 실제 삭제 | 가능 |
| ✅ | **깨끗한 기본값(1) → 적용(0) → 복원(1)** | 가능 |
| ✅ | 비관리자 실행 시 건너뛰기·권한 없음 집계 | 가능 |
| ✅ | 잠긴 파일 `사용 중` 집계, 스캔 취소·미확인 제외 | 가능 |
| ✅ | 재부팅 후 저널 유지·복원 | 가능 |
| ✅ | 복원 지점 생성, Windows 설정 18종 | 가능 |
| ✅ | 오프라인일 때 아이콘 대체(첫 글자) | 가능 |
| ⚠️ | HDD/SSD 게이팅(TRIM 버튼 숨김) | 가상 디스크 미디어 타입에 의존 → **불안정** |
| ❌ | HAGS·DLSS FG·셰이더 캐시·NVIDIA App | 가상 GPU라 무의미 |
| ❌ | 게임 FPS·입력 지연·창 모드 최적화 체감 | 실기 전용 |
| ❌ | 부팅 시간·시작프로그램 영향도 | 가상 부팅 로그라 무의미 |
| ❌ | 실제 SSD TRIM, 램 듀얼 채널 | 하드웨어 종속 |

---

## 1. 준비물

| 항목 | 내용 |
|---|---|
| 호스트 | Windows 11 Pro 이상 (Hyper-V 사용 가능) — 이 PC는 Pro |
| ISO | **Windows 11 Enterprise 평가판 (90일)** 권장. 일반 ISO는 정품 인증 없이도 테스트 가능하나 일부 제한 |
| 디스크 | VM 저장 공간 60~80 GB 여유 |
| 메모리 | 호스트 32 GB → VM 8 GB 배정 가능 |
| 앱 | `artifacts\publish\Optimizer.exe` (self-contained, .NET 설치 불필요) |
| (선택) | `dotnet-sdk-8.0` — 통합 테스트까지 돌릴 때만 |

> VM은 **인터넷 연결(Default Switch)** 로 두는 편이 좋다. favicon 캐시·Windows Update 동작까지 실제와 같아진다.
> 오프라인 테스트는 스위치를 잠시 `Not connected`로 바꿔서 한다.

---

## 2. 호스트에서 Hyper-V 준비

관리자 PowerShell:

```powershell
# 1) Hyper-V 기능 활성화 (재부팅 필요)
Enable-WindowsOptionalFeature -Online -FeatureName Microsoft-Hyper-V-All -All

# 재부팅 후 확인
Get-VMHost | Select-Object VirtualHardDiskPath, VirtualMachinePath
```

VM 생성:

```powershell
$vm   = "OptimizerTest"
$vhd  = "D:\VMs\OptimizerTest\disk.vhdx"   # 여유 있는 드라이브로 변경
$iso  = "D:\ISO\Win11_Enterprise_Eval.iso" # 실제 ISO 경로로 변경

New-VM -Name $vm -Generation 2 -MemoryStartupBytes 8GB `
       -NewVHDPath $vhd -NewVHDSizeBytes 80GB -SwitchName "Default Switch"

Set-VM -Name $vm -ProcessorCount 4 -AutomaticCheckpointsEnabled $false
Set-VMMemory -VMName $vm -DynamicMemoryEnabled $true -MinimumBytes 4GB -MaximumBytes 8GB

Add-VMDvdDrive -VMName $vm -Path $iso
$dvd = Get-VMDvdDrive -VMName $vm
Set-VMFirmware -VMName $vm -FirstBootDevice $dvd

Start-VM -Name $vm
```

설치 중 참고:

- **로컬 계정**으로 설치한다 (Microsoft 계정 로그인 불필요).
- 설치 직후 `Windows Update`는 **한 번만** 돌려 빌드를 맞춘다. 이후 테스트 중 자동 업데이트는 꺼 두는 편이 결과가 안정적이다.
- 화면 캡처는 `VMConnect` 창에서 `Ctrl+Alt+End` 대신 호스트의 캡처 도구를 쓴다.

---

## 3. 스냅샷 규칙

테스트는 **스냅샷 → 실행 → 판정 → 되돌리기** 순서로 한다. 이름은 아래로 통일.

```powershell
Checkpoint-VM -Name OptimizerTest -SnapshotName "baseline"

# 되돌리기
Restore-VMSnapshot -VMName OptimizerTest -Name "baseline" -Confirm:$false
Start-VM -Name OptimizerTest
```

| 스냅샷 | 만드는 시점 |
|---|---|
| `baseline` | Windows 설치 + 드라이버 + 앱 복사 직후 (가장 깨끗한 상태) |
| `before-cleanup` | 정리 테스트 직전 (더미 파일 생성 후) |
| `before-tweaks` | 트윅 전체 적용 직전 |
| `after-tweaks` | 전체 복원까지 끝난 뒤 (비교용) |

> `AutomaticCheckpointsEnabled $false` 로 두고 **수동 스냅샷만** 쓴다. 자동 체크포인트가 쌓이면 디스크가 금방 찬다.

---

## 4. VM 안에서 앱 배치

호스트에서 VM으로 exe를 복사하는 방법(둘 중 하나):

- VMConnect의 **클립보드 공유**로 복사/붙여넣기
- 또는 VM에서 호스트 공유 폴더 접근: `\\<호스트이름>\<공유폴더>\artifacts\publish\`

배치 위치 예: `C:\Tools\Optimizer.exe`

로그·저널 경로(문제 발생 시 확인):

```
%LOCALAPPDATA%\Optimizer\logs\yyyy-MM-dd.log
%LOCALAPPDATA%\Optimizer\journal\journal.json
%LOCALAPPDATA%\Optimizer\settings.json
```

---

## 5. 테스트 묶음

### T1. 기본값 기록 (적용 전)

`baseline` 스냅샷에서 실행. **"이 PC는 이미 0" 문제를 피하기 위한 단계**다.

```powershell
# 값이 실제로 존재하는지, 기본값이 무엇인지 먼저 기록한다
$cd = "HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager"
"PreInstalledAppsEnabled = " + (Get-ItemProperty $cd -Name PreInstalledAppsEnabled -ErrorAction SilentlyContinue).PreInstalledAppsEnabled
"OemPreInstalledAppsEnabled = " + (Get-ItemProperty $cd -Name OemPreInstalledAppsEnabled -ErrorAction SilentlyContinue).OemPreInstalledAppsEnabled
"SilentInstalledAppsEnabled = " + (Get-ItemProperty $cd -Name SilentInstalledAppsEnabled -ErrorAction SilentlyContinue).SilentInstalledAppsEnabled
"KeyboardDelay = " + (Get-ItemProperty "HKCU:\Control Panel\Keyboard" -Name KeyboardDelay).KeyboardDelay

# 나중에 비교할 수 있게 내보내기
mkdir C:\baseline -Force | Out-Null
reg export "HKCU\Control Panel\Keyboard" C:\baseline\keyboard.reg /y
reg export "HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager" C:\baseline\contentdelivery.reg /y
reg export "HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced" C:\baseline\explorer-advanced.reg /y
```

**합격 기준**: 4개 값이 기록되고, `PreInstalledAppsEnabled`가 **1 또는 값 없음**이어야 한다.
(0으로 나오면 이미 누군가 바꾼 이미지이므로 새 VM을 만들어야 검증 의미가 있다.)

결과 기록:

| 값 | 기대 | 실제 |
|---|---|---|
| `PreInstalledAppsEnabled` | 1 또는 없음 | |
| `OemPreInstalledAppsEnabled` | 1 또는 없음 | |
| `SilentInstalledAppsEnabled` | 1 또는 없음 | |
| `KeyboardDelay` | 1 (Windows 기본) | |

---

### T2. 최적화 63종 적용 → 확인 → 복원

> 화면에는 **62개**가 표시된다. `reg.mouse.accel`은 Windows 설정의 마우스 가속과 중복되어 숨김.

`baseline`(또는 `before-tweaks`) 스냅샷에서 실행.

1. 성능 최적화 → 상단 `37 / 63 적용` 같은 카운트 확인
2. **`전체 적용`** 클릭 → diff 미리보기 확인 → 적용
   - 복원 지점 생성이 실패해도 진행되는지 확인 (VM은 시스템 보호가 꺼져 있어 실패할 수 있음 — **정상 동작**)
3. 목록에서 모든 항목이 `적용됨`으로 바뀌는지 확인 (최대 6개 병렬 조회)
4. **`전체 복원`** 클릭 → 모든 항목이 `미적용`으로 돌아가는지 확인
5. `journal.json`이 비었는지 확인 (앱 종료 후 파일 열기)

**합격 기준**

- 적용 실패가 0건 (환경상 불가능한 항목은 `확인 불가`로 표시되는 것이 정상)
- 복원 후 `미적용`으로 돌아오고 저널이 빈다
- **키보드 지연**: T1에서 `KeyboardDelay=1`이었다면 복원 후 **1로 돌아와야 한다** (0이면 저널 복원 버그)
- **사전 설치 앱**: T1에서 1이었다면 복원 후 **1로 돌아와야 한다**

**주의**: 서비스 항목은 `Start` 값만 복원된다. 적용 시 중지된 서비스는 **자동으로 다시 시작되지 않으므로**,
복원 후 서비스 콘솔에서 수동 시작하거나 재부팅해야 원래대로 돌아온다. (앱의 알려진 동작)

선택: SDK가 설치돼 있으면 자동 왕복 테스트도 함께 실행한다.

```powershell
$env:OPTIMIZER_INTEGRATION='1'
dotnet test Optimizer.sln --filter "FullyQualifiedName~EngineIntegrationTests"
```

더 간단한 방법: **앱에 내장된 자가 점검**을 실행한다. VM에는 exe만 복사하면 된다.

```powershell
C:\Tools\Optimizer.exe --self-test=C:\self-test.txt
type C:\self-test.txt
```

- 종료 코드 `0` = 전부 통과, `1` = 실패, `2` = 앱이 실행 중이라 중단
- 9개 항목을 적용→확인→복원하고, 원래 값과 다르면 `FAIL`로 표시한다
- 저널이 점검 전후로 달라져도 실패로 판정한다
- **T2의 4~5단계를 이 결과로 대체할 수 있다** (수동 전체 적용/복원은 UI 확인용으로 1회만)

---

### T3. 파일 정리 37종 실제 삭제

`before-cleanup` 스냅샷에서 실행. **깨끗한 VM에는 대상 경로가 거의 없으므로 더미 파일을 먼저 만든다.**

```powershell
# 관리자 PowerShell
$dummy = 5MB
function New-Dummy($path) {
  New-Item -ItemType Directory -Force -Path (Split-Path $path) | Out-Null
  $bytes = New-Object byte[] $dummy
  [IO.File]::WriteAllBytes($path, $bytes)
}

New-Dummy "$env:TEMP\opt-dummy.tmp"
New-Dummy "$env:LOCALAPPDATA\CrashDumps\opt-dummy.dmp"
New-Dummy "$env:WINDIR\LiveKernelReports\opt-dummy.dmp"
New-Dummy "$env:LOCALAPPDATA\npm-cache\_dummy\opt-dummy.bin"
New-Dummy "$env:LOCALAPPDATA\pip\Cache\_dummy\opt-dummy.bin"
New-Dummy "$env:LOCALAPPDATA\Roblox\Downloads\opt-dummy.bin"
New-Dummy "$env:LOCALAPPDATA\Roblox\rbx-storage\00\opt-dummy.bin"

# 휴지통에 파일 하나 넣기
$f = "$env:TEMP\recycle-me.txt"; "x" | Out-File $f
Add-Type -AssemblyName Microsoft.VisualBasic
[Microsoft.VisualBasic.FileIO.FileSystem]::DeleteFile($f,'OnlyErrorDialogs','SendToRecycleBin')
```

절차:

1. 파일 정리 → `이 PC에 있는 항목만` **끄기** → `최대` 프리셋 → `정크 파일 스캔`
2. 스캔 결과에서 위 더미 경로가 잡히는지 확인
3. `선택 항목 삭제` → 확인 창 → 실행
4. 결과 확인: `확보 용량`, `파일 N개 삭제`, `건너뜀`, 실패 목록
5. 더미 파일이 실제로 사라졌는지 확인

**합격 기준**

- 더미 파일이 모두 삭제됨 (휴지통 포함)
- `%LOCALAPPDATA%\Roblox\Versions`, `%LOCALAPPDATA%\Roblox\LocalStorage`는 **지워지지 않음** (대상 아님)
- `%TEMP%\Roblox`는 `%TEMP%` 정리(temp.user)에 포함되어 **삭제되는 것이 정상**
- 실패 목록이 비어 있거나, 사유가 명확함
- **관리자로 실행하지 않은 경우**: `커널 라이브 덤프` 등 10종이 `권한 없음`으로 집계되고 나머지는 정상 삭제

---

### T4. 관리자 전용 경로

관리자 권한으로 앱 재시작(배너 → `관리자 권한으로 재시작`) 후:

| 항목 | 확인 |
|---|---|
| `커널 라이브 덤프` | `C:\Windows\LiveKernelReports`의 더미 파일 삭제됨 |
| `Windows 임시 파일` | `C:\Windows\Temp` 더미 삭제됨 |
| `Windows 구성 요소 로그` | `C:\Windows\Logs\CBS` 접근·삭제됨 |
| `NVIDIA 설치 캐시` | VM에 NVIDIA가 없으므로 목록에서 빠지는 것이 정상 |
| TRIM 검사 | VM 디스크가 HDD로 잡히면 `TRIM 켜기` 버튼이 **숨겨져야** 함 |

> TRIM 게이팅은 VM 디스크 미디어 타입에 따라 결과가 달라진다. 판정이 애매하면
> `storage.disk.type` 검사 결과를 먼저 확인하고, HDD/SSD 판정 자체가 `확인 불가`면 **판정 보류**로 기록한다.

---

### T5. 비관리자 · 잠금 · 취소

| 시나리오 | 방법 | 기대 |
|---|---|---|
| 비관리자 실행 | 앱을 일반 권한으로 실행 | 관리자 필요 항목은 **선택 불가(비활성)** 로 제외, 나머지 정상 |
| 잠긴 파일 | PowerShell에서 파일 핸들 유지 | `사용 중 N`으로 집계, 앱은 계속 진행 |
| 스캔 취소 | 스캔 중 `취소` (진행 8/32 부근) | 확인된 항목만 결과 유지, 나머지 `미확인` |
| 미확인 제외 | 취소 후 `선택 항목 삭제` | 확인 창에 `미확인 N개 항목은 제외됩니다`, 실제 삭제도 제외 |
| 전부 미확인 | 스캔 시작 직후 취소 | 정리 버튼 비활성 |

잠금 재현:

```powershell
$path = "$env:TEMP\opt-locked.tmp"
[IO.File]::WriteAllBytes($path, (New-Object byte[] 1MB))
$fs = [IO.File]::Open($path, 'Open', 'Read', 'None')   # 잠금 유지
# 테스트가 끝나면
$fs.Close()
```

---

### T6. 복원 지점 · Windows 설정 18종

1. 복원 지점 → `시스템 보호 켜기` → 지점 생성 → 목록에 표시되는지 확인
   - `Checkpoint-Computer : ServiceDisabled`가 나오면 게스트에서 `SDRSVC`를 켜고 `Enable-ComputerRestore -Drive C:\` 실행
2. Windows 설정 **16개**(카탈로그 18개 중 2개 숨김) → 항목 2~3개를 켜서 `적용됨` 확인 → 다시 눌러 복원
3. 탐색기 재시작이 필요한 항목은 재시작 버튼으로 반영되는지 확인

**합격 기준**: 적용/복원 왕복 후 모든 항목이 원래 상태로 돌아옴.

---

### T7. 재부팅 후 저널 유지

1. `HAGS` 또는 `네트워크 스로틀링`처럼 `재부팅 후 적용` 배지가 붙은 항목만 적용
2. VM 재부팅
3. 앱 재실행 → 해당 항목이 `적용됨`으로 표시되는지 확인
4. `전체 복원` → 저널이 남아 있어 정상 복원되는지 확인

**합격 기준**: 재부팅 후에도 상태 판정과 복원이 정상.

---

### T8. 오프라인 아이콘 대체

1. VM 네트워크를 `Not connected`로 변경
2. 앱 실행 → 파일 정리
3. 아이콘 캐시가 없는 항목이 **이름 첫 글자**로 표시되는지 확인
4. 네트워크 복구 후 앱 재실행 → favicon이 채워지는지 확인

---

## 6. 판정 기록 양식

복사해서 `docs\VM-RESULTS-<날짜>.md`로 저장.

```markdown
# VM 검증 결과 (YYYY-MM-DD)

- ISO: Win11 Enterprise Eval / 빌드:
- 앱: artifacts\publish\Optimizer.exe (해시)
- 스냅샷: baseline

| ID | 항목 | 기대 | 실제 | 판정 | 비고 |
|---|---|---|---|---|---|
| T1 | 기본값 기록 | PreInstalled=1 | | 합격/불합격/보류 | |
| T2 | 63종 왕복 | 실패 0, 저널 비움 | | | |
| T3 | 정리 37종 | 더미 전부 삭제 | | | |
| T4 | 관리자 경로 | 4종 삭제 성공 | | | |
| T5 | 잠금·취소 | 사용 중/미확인 집계 | | | |
| T6 | 복원 지점·설정 | 왕복 정상 | | | |
| T7 | 재부팅 저널 | 적용 유지·복원 | | | |
| T8 | 오프라인 아이콘 | 첫 글자 표시 | | | |

## 발견 사항
- 
```

---

## 7. 알려진 한계 (결과 해석 시 주의)

- **VM의 값은 실기와 다를 수 있다.** 예: VM에는 `NVIDIA`, `Steam`, `Roblox`가 없어 해당 정리 항목이 목록에서 빠지는 것이 정상.
- **복원 지점**은 VM에서 시스템 보호가 꺼져 있으면 실패한다. 앱은 실패해도 계속 진행하도록 설계돼 있으므로 **실패 자체를 버그로 보면 안 된다.**
- **서비스 복원**은 시작 유형만 되돌린다. 실행 상태는 수동 시작/재부팅이 필요.
- **TRIM 게이팅**은 가상 디스크 미디어 타입에 의존해 결과가 불안정하다. 확정은 실기 HDD에서.
- **HAGS·DLSS·셰이더·게임 성능**은 이 체크리스트 범위 밖이다.

---

## 8. 소요 시간

| 단계 | 첫 회 | 이후 |
|---|---|---|
| Hyper-V + ISO + 설치 | 60~90분 | — |
| T1~T2 | 20분 | 10분 |
| T3~T5 | 25분 | 15분 |
| T6~T8 | 20분 | 10분 |
| 스냅샷 되돌리기 | 2~5분 | 2~5분 |
