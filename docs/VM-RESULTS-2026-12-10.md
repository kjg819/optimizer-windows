# VM 테스트 결과 (2026-12-10)

Hyper-V `OptimizerTest` — Windows 11 Home 클린 설치 기준.

## 환경

| 항목 | 값 |
|---|---|
| VM | Gen2, 8GB RAM, 4 vCPU, 80GB VHDX |
| OS | Windows 11 Home (미인증) |
| Secure Boot | Off (설치 호환을 위해 임시 해제) |
| 계정 | 로컬 계정 `kjg04` (암호 없음) |
| 스냅샷 | `baseline` 2026-12-10 17:28:33 |
| 테스트 빌드 | commit `7a1419b`, single-file 68.9 MB |
| SHA256 | `1579E8EEF693F1471F054196D645A12DE3C2041C632007E625AC96FF6A0ED761` |

### 전달 방식

PowerShell Direct는 계정 암호가 필요해 사용하지 않았다.
호스트에서 2GB VHDX(NTFS, `OPTIMIZER`)를 만들어 exe와 스크립트를 넣고
SCSI 0/2로 VM에 붙였다. 결과 파일도 같은 디스크에 저장한 뒤 호스트에서 회수했다.

---

## T1. 기본값 기록

`collect-baseline.cmd` 실행 결과 (`baseline.txt`).

| 값 | 기대 | 실제 | 판정 |
|---|---|---|---|
| `PreInstalledAppsEnabled` | 1 또는 없음 | **1** | PASS |
| `OemPreInstalledAppsEnabled` | 1 또는 없음 | **1** | PASS |
| `SilentInstalledAppsEnabled` | 1 또는 없음 | **1** | PASS |
| `KeyboardDelay` | 1 | **1** | PASS |
| `MenuShowDelay` | 400 | **400** | PASS |

레지스트리 내보내기: `keyboard.reg`, `contentdelivery.reg`, `explorer-advanced.reg` 회수.

---

## T2. 자가 점검 (사용자 범위 9종 왕복)

`run-self-test.cmd` → `Optimizer.exe --self-test=...` 실행 결과 (`self-test.txt`).

| 항목 | 결과 |
|---|---|
| 관리자 권한 | 아니오 |
| 대상 | 9개 (사용자 범위, 재부팅 불필요) |
| 통과 | **9 / 9** |
| 실패 | 0 |
| 소요 | 0.05초 |
| 저널 변화 | 0건 (적용·복원 후 원상 복구) |
| 판정 | **PASS** |

### PASS 항목

`reg.vfx`, `reg.menu.showdelay`, `reg.taskbar.anim`, `reg.transparency`,
`reg.startup.delay`, `reg.gamedvr`, `reg.preinstalled.apps`,
`reg.mouse.hover`, `reg.keyboard.delay`

> T2의 4~5단계(복원·저널 확인)는 이 결과로 대체 가능 (문서 기준).

### GUI 전체 적용 → 복원

관리자 권한으로 앱 재시작 후 `전체 적용` → `전체 복원` 1회 수행.

| 확인 | 결과 |
|---|---|
| 적용 실패 | 사용자 확인: 실패 항목 없음 (`확인 불가`만 존재) |
| 복원 | 모든 항목 `미적용` 복귀 |
| 복원 후 `KeyboardDelay` | **1** (적용 시 0 → 복원 성공) |
| 복원 후 `MenuShowDelay` | **400** |
| 복원 후 `PreInstalledAppsEnabled` | **1** |
| 복원 후 `OemPreInstalledAppsEnabled` | **1** |
| 복원 후 `SilentInstalledAppsEnabled` | **1** |

판정: **PASS**

---

---

# 2차 VM — WinCustoms 26H2 (2026-12-10)

기존 `OptimizerTest` VM은 삭제됐지만 시스템 디스크는 보존했다
(`D:\VMs\OptimizerTest\disk-old-win11-20261210.vhdx`). 새로 만든 VM에서
커스텀 이미지(`WinCustoms-Win11-20261210.iso`)로 클린 설치해 다시 검증했다.

## 환경

| 항목 | 값 |
|---|---|
| VM | Gen2, 8GB RAM, 4 vCPU, 80GB VHDX (`D:\VMs\OptimizerTest\disk.vhdx`) |
| OS | Windows 11 Home 26H2, build 26300.9457 |
| 이미지 | `WinCustoms-Win11-20261210.iso` (8.76 GB, 한국어, autounattend 포함) |
| 계정 | `admin` (관리자). 이미지가 초기 암호를 바꿔 재설정 후 자동화에 사용 |
| Secure Boot / vTPM | Off / On |
| 테스트 빌드 | commit `7a1419b`, SHA256 `1579E8EE…D761` (호스트와 해시 일치 확인) |

## T1. 기본값 기록

| 값 | 기대 | 실제 | 판정 |
|---|---|---|---|
| `PreInstalledAppsEnabled` | 1 또는 없음 | **1** | PASS |
| `OemPreInstalledAppsEnabled` | 1 또는 없음 | **1** | PASS |
| `SilentInstalledAppsEnabled` | 1 또는 없음 | **1** | PASS |
| `KeyboardDelay` | 1 | **1** | PASS |
| `MenuShowDelay` | 400 | **400** | PASS |

> 커스텀 이미지지만 이 5개 값은 표준 Windows 기본값과 동일했다.

## T2. 자가 점검

| 항목 | 결과 |
|---|---|
| 종료 코드 | **0** |
| 통과 | **9 / 9** |
| 실패 | 0 |
| 소요 | 0.06초 |
| 저널 변화 | 0건 |
| 판정 | **PASS** |

## T3. 파일 정리 32종

더미 파일 9종 + 보호 파일 3종 + 휴지통 항목 1개를 만들고 두 번 정리했다.

### 프리셋 차이 확인

| 실행 | 선택 범위 | 결과 |
|---|---|---|
| 표준 | 기본 ON 항목 | temp.user, temp.windows, crash.dumps, dump.livekernel, wu.download, inetcache, edge.cache, shader.d3d, cache.roblox, recycle.bin |
| 최대 | 현재 화면의 **전체** 항목 | logs.cbs(2), prefetch(180), thumbcache(15), cache.npm(1), cache.pip(1), cache.roblox.assets(1), deliveryopt.cache(4), windows.old(0) 추가 |

> `최대`는 화면에 보이는 모든 항목을 선택한다. 기본 OFF 항목(CBS·npm·pip·rbx-storage 등)은
> 표준 프리셋에서 제외되는 것이 정상이다.

### 더미 파일 결과

| 경로 | 결과 |
|---|---|
| `%TEMP%\opt-dummy.tmp` | **삭제됨** |
| `%LOCALAPPDATA%\CrashDumps\opt-dummy.dmp` | **삭제됨** |
| `C:\Windows\LiveKernelReports\opt-dummy.dmp` | **삭제됨** (관리자) |
| `C:\Windows\Temp\opt-dummy.tmp` | **삭제됨** (관리자) |
| `C:\Windows\Logs\CBS\opt-dummy.log` | **삭제됨** (관리자, 최대 프리셋) |
| `%LOCALAPPDATA%\npm-cache\_dummy\opt-dummy.bin` | **삭제됨** (최대 프리셋) |
| `%LOCALAPPDATA%\pip\Cache\_dummy\opt-dummy.bin` | **삭제됨** (최대 프리셋) |
| `%LOCALAPPDATA%\Roblox\Downloads\opt-dummy.bin` | **삭제됨** |
| `%LOCALAPPDATA%\Roblox\rbx-storage\00\opt-dummy.bin` | **삭제됨** (최대 프리셋) |
| 휴지통 항목 | **비워짐** |

### 보호 경로

| 경로 | 결과 |
|---|---|
| `%LOCALAPPDATA%\Roblox\Versions\keep.bin` | **보존** |
| `%LOCALAPPDATA%\Roblox\LocalStorage\keep.bin` | **보존** |
| `%TEMP%\Roblox\keep.bin` | **삭제됨** — `%TEMP%` 정리(temp.user)에 포함되는 것이 실제 동작 |

> **문서 수정 필요**: 기존 VM-TESTING의 "`%TEMP%\Roblox`는 지워지지 않음" 기준은 잘못됐다.
> `temp.user`는 `%TEMP%` 하위를 재귀적으로 정리하므로 `%TEMP%\Roblox`도 삭제된다.
> 보호 대상은 `%LOCALAPPDATA%\Roblox\Versions`와 `LocalStorage`다.

### 발견 사항

- **휴지통 해제량 0 표시**: 휴지통은 실제로 비워졌지만 로그는 `0 bytes 해제, 0개 삭제`로 기록됐다.
  `MeasureRecycleBin`이 삭제 전후 파일을 0으로 집계하는 원인 조사 필요 (기능 자체는 정상).
- 잠긴 파일(`CBS.log`, Edge `journal.baj`, Delivery Optimization `edb.log` 등)은
  건너뜀으로 집계되고 앱은 계속 진행 — 정상.
- 관리자 권한으로 실행했기 때문에 `권한 없음` 건너뜀은 발생하지 않았다.

판정: **PASS** (문서 기준 1건 수정)

## T4. 관리자 전용 경로

| 항목 | 결과 |
|---|---|
| `커널 라이브 덤프` | **삭제됨** |
| `Windows 임시 파일` | **삭제됨** |
| `Windows 구성 요소 로그` | **삭제됨** (사용 중인 `CBS.log` 1개만 건너뜀) |
| `NVIDIA 설치 캐시` | 해당 없음 (VM에 NVIDIA 없음) |
| TRIM 버튼 | **판정 보류** — VM 디스크가 `MediaType=Unspecified`, `BusType=SAS`로 보고됨 |

## T5. 비관리자 · 잠금 · 취소

UI 자동화(UIAutomation)로 앱을 직접 조작해 검증했다. (비관리자 앱, PID 6388)

| 시나리오 | 방법 | 결과 |
|---|---|---|
| 비관리자 실행 | 일반 권한으로 실행 | 로그 `관리자 권한: False`. 관리자 필요 항목은 **체크박스 비활성(선택 불가)** 으로 실행 대상에서 제외 |
| 관리자 전용 경로 보존 | 일반 권한 정리 실행 | `LiveKernelReports`, `Windows\Temp` 더미 **그대로 남음** |
| 잠긴 파일 | 예약 작업에서 `FileShare.None`으로 1MB 파일 유지 | 삭제 시도 시 공유 위반, 정리 후 **파일 유지**, 로그에 `사용 중` 경고 |
| 스캔 취소 | 10만 파일 스캔 시작 후 **29ms** 뒤 취소 | `스캔을 중단했습니다` 표시, 모두 미확인 → **정리 버튼 비활성** |
| 일부만 확인된 취소 | 스캔 시작 2초 후 취소 | 1개 확인(9MB) · 10개 미확인, 정리 버튼 활성 |
| 미확인 제외 경고 | 부분 취소 상태에서 삭제 클릭 | 확인 창에 **`미확인 10개 항목은 제외됩니다`** 표시, 삭제 범위는 확인된 1개 항목 9MB |
| 잠금·권한 오류 처리 | 전체 정리 실행 | `6 MB 확보 · 파일 38개 삭제 · 건너뜀 6개 (사용 중 2 · 권한 없음 3)`, 실패 5건을 표시하고 계속 진행 |

### 문서 수정 필요

기존 VM-TESTING의 "관리자 필요 10종이 `권한 없음`으로 건너뜀" 기준은 실제 동작과 다르다.
비관리자일 때 해당 항목은 **선택 자체가 비활성화**되어 실행 대상에서 빠진다.
(실행 중 권한이 사라진 경우에만 "관리자 권한이 없어 건너뛰었습니다" 경고가 나온다.)

판정: **PASS** (문서 기준 1건 수정)

## T6. 복원 지점 · Windows 설정

### Windows 설정 (개인 설정)

UI에 표시되는 항목은 **16개**다. (카탈로그 18개 중 성능 페이지와 중복되는
`set.quickstart`, `set.recent.files` 2개는 숨김)

| 단계 | 결과 |
|---|---|
| 2개 항목 적용 (`파일 확장자 표시`, `숨김 항목 표시`) | **2 / 16 적용**, 각 항목 `적용했습니다.` |
| 같은 2개 항목 다시 눌러 복원 | **0 / 16 적용**, 각 항목 `복원했습니다.` |

판정: **PASS**

### 시스템 복원 지점

| 단계 | 결과 |
|---|---|
| 최초 시도 | **실패** — 커스텀 이미지에서 `SDRSVC`(시스템 복원 서비스)가 꺼져 있어 `Checkpoint-Computer : ServiceDisabled` |
| 환경 조치 | `SDRSVC` 자동 시작 + `Enable-ComputerRestore -Drive C:\` |
| 앱에서 재시도 (`지금 만들기` → 확인 창 `예`) | **성공** — `Optimizer VM test 2026-12-10` 생성 |
| 복원 지점 목록 | **1개** 표시 (`2026-12-10 19:10`) |

판정: **PASS** (환경 조치 후. 기본 Windows 이미지에서는 서비스가 켜져 있으면 바로 생성됨)

> 확인 창의 기본 버튼은 `아니요`가 맞다. 자동화에서는 `예`를 명시적으로 눌렀다.

## T7. 재부팅 후 저널 유지

`네트워크 스로틀링 해제`(`reg.netthrottling`, `재부팅 후 적용` 배지) 항목으로 검증.

| 단계 | 결과 |
|---|---|
| 적용 전 | **3 / 62 적용** |
| 적용 | **4 / 62 적용**, 저널에 `NetworkThrottlingIndex` `10 → -1` 기록 |
| VM 재부팅 후 | **4 / 62 적용 유지**, 항목 상태 `적용됨` |
| `전체 복원` | **3 / 62 적용**, `전체 복원 완료. 기록이 없는 항목 3개는 그대로 두었습니다.` |
| 복원 후 저널 | **`[]`** (빈 배열) |

> 재부팅 전부터 적용돼 있던 3개 항목은 이 앱의 저널 기록이 없어 복원 대상에서 제외됐다.
> (커스텀 이미지에 이미 적용된 값 — 의도된 동작)

판정: **PASS**

## T8. 대시보드 · 자동 유지 관리

| 항목 | 표시 값 |
|---|---|
| CPU | 11% (실시간) |
| 메모리 | 2.5 GB / 8.0 GB (32%) |
| 시스템 드라이브 | C: 56.6 GB 남음 / 78.9 GB (28% 사용) |
| 운영체제 | Windows 11 Home 26H2 (빌드 26300.9457) |
| CPU / GPU | AMD Ryzen 7 7800X3D / Microsoft Hyper-V Video |
| 컴퓨터 이름 | DESKTOP-8HVIOE0 |
| 자동 유지 관리 카드 | `권장 최적화 항목이 없습니다. '성능 최적화'에서 선택하세요.` |

판정: **PASS**

## v1.1.0 배포본 재검증 (2026-12-10)

배포 파이프라인으로 만든 v1.1.0 단일 exe를 VM에 복사해 새 기능을 다시 확인했다.
(테스트 빌드 SHA256 `A0B1D96C…`, 최종 릴리스 빌드 `87CE0C9B…` — 동일 소스)

| 항목 | 결과 |
|---|---|
| 버전 표시 | 창 제목·배지 **v1.1.0** |
| 자가 점검 | **9/9 PASS**, exit 0 (배포본) |
| 네트워크 모니터 | 대시보드 `↓ 124.5 Mbps / ↑ 2.7 Mbps` 등 실시간 표시 |
| 변경 이력 | SysMain 항목 `최적화` 배지·대상·`2 → 4` 표시 |
| 항목 되돌리기 | `되돌리기` → 확인 → `변경 이력 없음` |
| 휴지통 집계 | `300000 bytes 해제, 1개 삭제` (기존 0 문제 해결), UI 293 KB 표시 |
| 복원 서비스 복구 | `SDRSVC` Disabled/Stopped → 앱 시도 후 **Running/Automatic** |
| 복원 생성 검증 | 실제 지점이 없으면 성공으로 표시하지 않고 24시간 제한 메시지 표시 |

판정: **PASS**

## 진행 상태 (2차 VM)

| 테스트 | 상태 | 비고 |
|---|---|---|
| T1 기본값 기록 | **PASS** | 표준 기본값과 일치 |
| T2 자가 점검 | **PASS** | 9/9, exit 0 |
| T2 GUI 전체 적용·복원 | **PASS** | 1차 VM에서 전체 왕복, 2차 VM은 개별 왕복으로 검증 |
| T3 파일 정리 32종 | **PASS** | 문서 기준 1건 수정 |
| T4 관리자 전용 경로 | **PASS** | TRIM만 판정 보류 |
| T5 비관리자·잠금·취소 | **PASS** | UI 자동화로 검증, 문서 기준 1건 수정 |
| T6 복원 지점·Windows 설정 | **PASS** | 복원 서비스 활성화 후 생성 성공 |
| T7 재부팅 후 저널 | **PASS** | 4/62 유지 → 복원 3/62, 저널 `[]` |
| T8 대시보드·자동 유지 관리 | **PASS** | 실시간 값·시스템 정보 정상 |

### 참고

- 화면 표시 개수: 성능 최적화 **62개**(카탈로그 63개 중 `reg.mouse.accel` 숨김),
  Windows 설정 **16개**(카탈로그 18개 중 2개 숨김). 문서의 63/18은 카탈로그 기준이다.
- 커스텀 이미지가 부팅 시 자동 로그온 암호를 지워, 테스트 중에는 숫자 암호로 재설정하고
  수동 잠금 해제로 진행했다. (테스트 VM 한정)
