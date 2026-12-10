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

## 진행 상태

| 테스트 | 상태 | 비고 |
|---|---|---|
| T1 기본값 기록 | **PASS** | |
| T2 자가 점검 + GUI 왕복 | **PASS** | 실패 0, 복원 값 일치 |
| T3 파일 정리 32종 | 대기 | 더미 파일 준비됨 (`make-dummy.cmd`) |
| T4 관리자 전용 경로 | 대기 | |
| T5 비관리자·잠금·취소 | 대기 | |
| T6 복원 지점·Windows 설정 | 대기 | |
| T7 재부팅 후 저널 | 대기 | |
| T8 대시보드·자동 유지 관리 | 대기 | |
