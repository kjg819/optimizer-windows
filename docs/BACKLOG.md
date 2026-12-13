# 다음 업데이트 후보 (v7+)

외부 자료 3건을 현재 코드베이스(트윅 63 · 검사 57 · 정리 37 · Windows 설정 18)와 대조해 정리한 목록.
작성 기준: 2026-12, 앱 v6 (v7-C 반영 후 갱신).

참고 자료

| # | 자료 | 읽은 범위 |
|---|---|---|
| 1 | [Lutimize 공지사항](https://lutimize.com/notices/) | 1.4.0 ~ 1.8.6 (17건 중 업데이트 10건) |
| 2 | [나무위키 최적화 프로그램 3.1](https://namu.wiki/w/최적화%20프로그램#s-3.1) | Windows 자동 유지 관리 절 |
| 3 | [무지개블로 티스토리](https://rebil85.tistory.com/108) | 무료 배포 앱 기능 소개 |

> 대원칙: **"효과가 확인되지 않은 항목은 넣지 않거나, 넣더라도 근거를 낮게 표시하고 기본 OFF"**. 세 자료가 공통으로 지적하는 것은 "최적화 앱이 오히려 시스템을 망가뜨린다"는 점이다.

---

## 우선순위 요약

| 순위 | 묶음 | 내용 | 난이도 | 위험 |
|---|---|---|---|---|
| 1 | v7-A | 자동 유지 관리 카드 · 검사 3종 · TRIM 켜기 (완료: v7) | 낮음 | 없음 |
| 2 | v7-B | 파일 정리 5종 · 건너뛴 항목 용량 표시 (완료: v7-B) | 낮음 | 낮음 |
| 3 | v7-C | 최적화 2종 + Roblox 캐시 (완료: v7-C) · 창 모드 최적화는 보류 | 낮음 | 중간 |
| 4 | v7-D | Ultimate 전원 · 네트워크 공유 진단 · ~~유틸 링크~~(제외) | 중간 | 중간 |
| — | 보류 | 미사용 드라이버 패키지 삭제 | 높음 | 높음 |
| — | 제외 | 레지 클리너 · RAM 클리너 · BitLocker 해제 · Defender 조작 · 타이머 조정 | — | 높음 |

---

## v7-A — 안전 · 즉시 체감 ✅ 완료(v7)

> 구현 결과: `CheckFix`(검사 카드의 실행 동작) 공통 구조를 만들고 아래 3가지를 얹었다.
> `자동 유지 관리`는 **실행 버튼 대신 켜기/되돌리기**로 구현했다 — 이 빌드(26H2)에는 `\Microsoft\Windows\TaskScheduler\` 폴더가 비어 있어 `Idle Maintenance` 작업을 찾을 수 없었다. 대시보드 카드는 v7-B에서 완료했다.

### A-1. Windows 자동 유지 관리 카드

나무위키 3.1의 결론은 "자동 유지 관리를 끄라는 정보는 잘못됐다"이다. 우리 앱은 이 기능을 건드리지 않으므로 안전하지만, 아예 다루지 않아 빈틈으로 남아 있다.

- **읽기**: `Get-ScheduledTaskInfo -TaskPath "\Microsoft\Windows\TaskScheduler\" -TaskName "Idle Maintenance"` → `LastRunTime`, `LastTaskResult`
  - ⚠️ Windows 11 26H2(26300.9974) 실측: 해당 폴더에 작업이 없어 `Get-ScheduledTask -TaskPath`가 실패한다. 작업 이름은 언어별로 번역되므로 **경로·이름 하드코딩 금지**
- **끔 여부**: `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Schedule\Maintenance` → `MaintenanceDisabled` (DWORD, 정상은 0 또는 값 없음) ← **이 값으로 구현**
- **실행**: `schtasks /Run /TN "\Microsoft\Windows\TaskScheduler\Idle Maintenance"` (관리자)
- **문구**: "이 기능은 끄지 마세요. Windows가 직접 접근할 수 없는 시스템 데이터를 정리합니다." 를 카드 안에 고정 표시
- **위치**: 대시보드 카드 1개 + 시스템 검사 항목 1개(`os.maintenance`) — ✅ 둘 다 구현 (카드는 v7-B)
- **주의**: 실행 중에는 CPU·디스크 사용률이 올라간다. "작업 중에는 실행하지 마세요" 안내 필요

### A-2. 검사 3종 추가

| ID | 항목 | 구현 | 근거 |
|---|---|---|---|
| `perf.memory.channel` | 램 싱글 채널 | `Win32_PhysicalMemory` 개수 vs `Win32_PhysicalMemoryArray.MemoryDevices`(슬롯 수) 비교. `InterleavePosition`으로 보조 판정 | 소프트웨어 설정보다 게임 성능 영향이 큼 (루티미제 1.8.1) |
| `perf.filterkeys` | 필터 키 | `SystemParametersInfo(SPI_GETFILTERKEYS)` + `FILTERKEYS` 구조체 `dwFlags` | "키보드가 늦게 먹는다"의 실제 원인 (루티미제 1.8.1) |
| `sec.memory.integrity` **보강** | 메모리 무결성 재부팅 대기 | 기존 검사에 `Enabled=1` vs `Win32_DeviceGuard.SecurityServicesRunning`에 2(HVCI) 포함 여부 비교 추가 | "켰는데 왜 아직 꺼져 있나" 문의 차단 |

- 필터 키는 레지스트리 `Flags` 값을 직접 해석하지 말고 `SystemParametersInfo` API를 쓴다. `Flags` 비트 해석이 빌드마다 달라 오판이 잦다.
- 램 슬롯 수는 `Win32_PhysicalMemoryArray`에서 읽는다. WMI가 막힌 환경에서는 `확인 불가`로 떨어뜨린다.

### A-3. SSD TRIM 켜기 액션

현재 `storage.trim` 검사는 있으나 고치는 동작이 없다.

- **읽기**: `fsutil behavior query DisableDeleteNotify` → `NTFS DisableDeleteNotify = 0`이면 정상
- **켜기**: `fsutil behavior set DisableDeleteNotify 0` (관리자)
- **UI**: 검사 결과 카드에 `TRIM 켜기` 버튼. `권장`·`문제` 상태일 때만 노출
- **복원**: 이전 값(0/1)을 저널에 기록. `DisableDeleteNotify`는 ReFS·NTFS 두 줄이 나오므로 **NTFS 줄만** 파싱한다
- **전제**: SSD일 때만 버튼 노출 — ✅ 구현. `storage.disk.type`이 HDD로 확인되면 버튼을 숨긴다

---

## v7-B — 파일 정리 확장 ✅ 완료(v7-B)

> 구현 결과: 아래 5종을 넣었다. 실측 결과
> npm 83 MB · pip 3.7 GB · NVIDIA Downloader 773 MB · WebView2 4개 앱 167 MB 였다.
> Roblox는 v7-C에서 설치를 확인해 경로를 실측하고 두 항목으로 추가했다.
> `건너뜀 용량`도 함께 구현했고, TRIM 버튼 SSD 게이팅과 대시보드 자동 유지 관리 카드도 끝냈다.

경로 화이트리스트(`PathGuard`) 기반이라 위험이 낮다.

| ID | 항목 | 경로 | 기본 | 비고 |
|---|---|---|---|---|
| `dump.livekernel` | 커널 라이브 덤프 | `%WINDIR%\LiveKernelReports` | ON | 그래픽 드라이버 멈춤 기록 · 관리자 |
| `cache.webview2` | WebView2 앱 캐시 | `%LOCALAPPDATA%\*\EBWebView\*\Cache` | ON | 프로필 루트(쿠키·로그인)는 건드리지 않고 Cache/Code Cache/GPUCache만 |
| `cache.nvidia` | NVIDIA 설치 캐시 | `%ProgramData%\NVIDIA Corporation\Downloader` | OFF | `config` 폴더는 남긴다 · 관리자 |
| `cache.npm` | npm 캐시 | `%LOCALAPPDATA%\npm-cache` | OFF | 개발자만 해당 |
| `cache.pip` | pip 캐시 | `%LOCALAPPDATA%\pip\Cache` | OFF | 동일 |
| `cache.roblox` | Roblox 설치·로그 캐시 | `%LOCALAPPDATA%\Roblox\Downloads`, `logs`, `OTAPatchBackups` | ON | ✅ v7-C 확정 · `Versions`는 제외 |
| `cache.roblox.assets` | Roblox 에셋 캐시 | `%LOCALAPPDATA%\Roblox\rbx-storage` | OFF | ✅ v7-C 추가 · 재다운로드 비용 큼 |

### B-1. "건너뛴 항목" 용량 표시 ✅

현재 정리 결과는 실패 목록만 보여준다. 루티미제 1.8.1은 "사용 중이라 건너뛴 용량"을 알려줘 신뢰를 얻었다.

- 결과 요약에 `건너뜀 N개 · 약 X GB` 추가
- 실패 사유를 `사용 중` / `권한 없음` / `경로 없음`으로 구분
  - 구현: `CleanupExecuteResult.SkippedBytes` + `InUseFiles`/`DeniedFiles`. `경로 없음`은 대상이 목록에서 빠지므로 별도 집계하지 않는다
- "해당 프로그램을 닫고 다시 실행하면 그만큼 더 확보됩니다" 안내 문구

### B-2. v7-A 잔여 (함께 완료) ✅

- TRIM 버튼을 **SSD일 때만** 노출 — `storage.disk.type`이 HDD면 카드에서 버튼을 숨긴다
- 대시보드에 **Windows 자동 유지 관리** 카드 추가 — 켜짐/꺼짐/확인 불가 + "끄지 마세요" 고정 안내

### B-4. 스캔 취소 시 부분 결과 처리 ✅

스캔을 취소하면 `_isScanned`가 갱신되지 않아 이전 스캔 값이 남은 채로 `정리` 버튼이 활성화됐다.
(표시 용량과 실제 삭제 확인 창 숫자가 어긋날 수 있었음)

- 스캔 시작 시 모든 항목의 스캔 결과를 비운다 → 이전 값이 섞이지 않는다
- 취소되면 확인한 항목만 결과를 남기고, 나머지는 **`미확인`** 으로 표시
- 정리 대상 = `선택 + 경로 있음 + 이번 스캔에서 확인됨`
- 오른쪽 패널에 `N개 선택 · 미확인 M개 제외`, 부분 스캔이면 `확인된 N / M개 항목 기준`
- 정리 확인 창에도 `미확인 N개 항목은 제외됩니다`를 덧붙인다

### B-3. 경로 존재 여부 고정 버그 (배포 후 제보 → 수정 완료) ✅

`CleanupItemViewModel.IsAvailable`을 **생성 시점 값으로 고정**해 두어서, 그때 경로가 잡히지 않으면
그 세션 내내 `이 PC에 있는 항목만` 필터에서 빠졌다. (WebView2 캐시가 실제로 있는데도 목록에 안 보임)

- 스캔 시작 시 모든 항목의 경로 존재 여부를 다시 확인하고, 바뀐 항목이 있으면 필터 뷰와 `N / 32개 표시`를 갱신
- `이 PC에 있는 항목만` 필터를 켤 때도 재확인
- `WebView2Caches()`에서 앱 폴더 하나가 잠겨 있어도 나머지 앱 캐시는 계속 찾도록 try/catch 분리

---

## v16 — 주사율 · 메모리 속도 검사 ✅ 완료

- `display.refresh` — 현재 주사율/해상도 표시, 보고된 최대치보다 낮으면 `권장`
  - WMI `Win32_VideoController`의 `CurrentRefreshRate`/`MaxRefreshRate` 사용. 최대치를 확정할 수 없는 경우 `참고`로 표시
- `perf.memory.speed` — `ConfiguredClockSpeed`와 SPD `Speed` 비교
  - 설정이 SPD보다 낮으면 `권장`(XMP/EXPO 꺼짐 가능), 높으면 `참고`(적용으로 보임)
  - BIOS 설정은 앱에서 변경하지 않음
- 게임 모드는 기존 검사(`perf.gamemode`)를 그대로 사용 (중복 추가하지 않음)
- 검사 57 → **59개**

---

## v15 — CI 추가 ✅ 완료

- GitHub Actions 워크플로 추가 (`.github/workflows/ci.yml`)
  - `main` push / PR / 수동 실행
  - Windows 러너에서 **Release 빌드 → 테스트 80개 → 단일 파일 publish 검증**
  - 동시 실행 취소, 20분 제한, 최소 권한(`contents: read`)
- 첫 실행 성공(1분 47초), README에 CI 배지 추가
- 액션은 최신 메이저(`checkout@v7`, `setup-dotnet@v6`) 사용

---

## v14 — 빈 상태 · 작은 화면 ✅ 완료

- 시작프로그램: 검색·필터 결과가 없을 때 `조건에 맞는 항목이 없습니다.` 안내
- 복원 지점: 비어 있을 때 만들기 방법과 시스템 보호 조건을 안내
- 창 최소 높이를 680 → **480**으로 낮추고, 저장된 창 크기를 **작업 영역 안으로 제한**
  - 1024×480 이상에서 스크롤로 사용 가능 (150% 배율의 1366×768은 가로 폭이 부족해 지원 범위 밖)

---

## v13 — 검사 검색 · 단축키 ✅ 완료

- 시스템 검사에 **검색** 추가 — 제목·설명·근거·조치·상태·분류로 필터
- 검색 결과가 없으면 `조건에 맞는 항목이 없습니다.` 표시
- **단축키**: `Ctrl+F` 검색 포커스, `F5` 새로 고침/재검사, `Esc` 검색 지우기
  - 성능 최적화 · 시작프로그램 · 시스템 검사
- 파일 정리 프리셋 툴팁에 "현재 화면에 보이는 항목 기준" 명시

---

## v12 — UI 편의성 ✅ 완료

- **파괴적 확인 창의 기본 버튼을 `아니요`로** 변경 — Enter 키로 실수 삭제/종료 방지
  - 파일 정리, 전체 복원, 기본값 초기화, 복원 지점 삭제, 정리 중 창 닫기
- **페이지 전환 시 스크롤을 맨 위로** 이동
- 복원 지점: 관리자 권한이 없을 때 `복원 지점 없음` 대신 **`확인 불가` / `관리자 권한 필요`** 표시
- 시스템 검사: 완료 상태 문구 중복 제거(`검사 완료 · N개 항목 확인`), 그룹 헤더를 `문제·권장 N개`로 명확화

---

## v11 — 좁은 창 레이아웃 수정 ✅ 완료

창 폭을 줄였을 때 글씨와 버튼이 겹치던 문제를 수정했다.

- 성능 최적화: 설명 문구와 `적용 전 시스템 복원 지점 생성` 체크박스를 **2열 레이아웃**으로 분리, 문구 줄바꿈
- 시스템 검사: 상태 칩과 우측 요약 문구를 2열로 분리
- 파일 정리: 필터 버튼과 `N / M개 표시`를 2열로 분리
- 검증용 `--render-preview ... --width=<px>` 옵션 추가 (1024 / 1420 렌더 확인)

---

## v10 — 안전성 다듬기 ✅ 완료

점검에서 나온 사고 가능 항목을 수정했다.

- **프리셋을 현재 보기 기준으로 제한** — 분류 태그를 켠 채 `최대`를 눌러 보이지 않는 항목까지 선택되던 문제
- 다른 분류에 선택된 항목이 있으면 `현재 보기 밖 N개` 표시
- 삭제 확인 창에 **분류별 개수**(임시/캐시/휴지통) 표시
- `전체 복원` 실행 전 확인 창 추가
- 파일 정리 중 창을 닫으려 하면 확인
- **읽기 전용 파일**은 속성 해제 후 1회 재시도
- 복원 지점 생성 실패를 최종 상태 메시지에 표시
- 분류 변경 시 목록 맨 위로 스크롤

---

## v9 — 파일 정리 분류 태그 ✅ 완료

파일 정리 목록을 `전체 / 임시 파일 / 캐시 / 휴지통` 태그로 모아 볼 수 있게 했다.

- `CleanupCategory`(Temp / Cache / RecycleBin) 추가 — 정리 대상 ID별로 분류를 명시
- 상단 태그: 선택한 분류만 표시하고, 태그 옆에 **이 PC에 있는 항목 수**를 표시
- `이 PC에 있는 항목만` 필터와 함께 적용(AND)
- 새 정리 대상을 추가하면서 분류를 빠뜨리면 테스트가 실패하도록 `CleanupCategories.IsKnown` 검증 추가

---

## v8 — 프로젝트 점검 ✅ 완료

정적 분석(`AnalysisMode=All`) + 코드 리뷰 + 재현 실험으로 찾은 항목.

### 고친 것

| 등급 | 문제 | 수정 |
|---|---|---|
| P1 | PowerShell 한글이 `????`로 깨짐 | `ProcessRunner.RunPowerShell` 추가 — 모든 스크립트에 `[Console]::OutputEncoding=UTF8` 접두사. 검사·부팅 영향도·복원 지점·휴지통 통합 |
| P1 | `timeout`이 동작하지 않음 | stdout/stderr **동시 비동기 읽기** + `WaitForExit(timeout)` + 초과 시 트리 종료 |
| P1 | 파이프 교착 가능 | 두 스트림 동시 읽기 (`Collect`) |
| P1 | 정리 취소 불가 | 엔진에 `ct` 전달, 정리용 CTS + `취소` 버튼을 스캔·정리 공통으로 |
| P2 | 저널 손상이 조용히 넘어감 | `JournalStore.LoadFailed` + 대시보드 경고 배너, `.corrupt` 보존 |
| P2 | Downloads 보호가 하드코딩 | `User Shell Folders`의 Downloads GUID를 읽어 OneDrive 리디렉션까지 보호 |
| P2 | 설정 파일 비원자적 저장 | 임시 파일 → `File.Move` 교체 |
| P2 | 배포 스크립트가 실행 중 앱에서 실패 | 시작 시 감지해 안내 후 종료, `-StopRunningApp` 옵션 |
| P2 | UI 스레드 400ms/80ms 대기 | `await Task.Delay(400)`, 모니터 프라임 대기 제거 |
| P2 | 검사 57개 완전 순차 | 최대 4개 동시 실행 (`SemaphoreSlim`) + 진행률 유지 |
| P3 | 죽은 private 필드 2개 | 제거 |
| P3 | P/Invoke DLL 검색 경로 미지정 | 전부 `DefaultDllImportSearchPaths(System32)` 추가 |
| P3 | 중괄호 스타일 불일치 3곳 | 정리 |
| P2 | 우클릭 메뉴가 이미 있던 키를 덮어쓰면 복원 안 됨 | 값 전체를 JSON 스냅샷으로 저장하고, 복원 시 원래 값·종류를 그대로 재작성 |
| P3 | 테스트가 실제 앱 로그에 ERROR를 남김 | `Log.DirectoryOverride` 추가 — 손상 저널 테스트는 임시 로그 폴더 사용 |
| P2 | 성능/설정 페이지가 같은 값을 중복 관리 (3건) | 화면에서만 숨김(카탈로그 유지). 숨긴 항목도 `전체 복원`에 포함해 기존 저널 복원 보장 |
| P2 | `win32priority`가 근거 낮음인데 표준 프리셋에 포함 | 표준 프리셋에서 제외, 카드에 `표준 프리셋 제외` 표시 |

실측: timeout 800ms 지정 시 **4.25초 → 0.85초** 반환. 한글 출력 회귀 테스트 추가. 검사 57개 동시 실행으로 전체 검사 시간 단축. 테스트 실행 전후 앱 로그 ERROR 증가 **0건**.

### 추후

- 창 모드 게임 최적화(v7-C 보류) — 문자열 병합·부분 복원 설계 필요
- Home 에디션 VM 검증 — 다중 버전 ISO 준비 후 `docs\VM-TESTING.md` 절차로 진행

---

## v7-C — 최적화 항목 + Roblox 캐시 ✅ 완료(v7-C)

> 구현 결과: 창 모드 게임 최적화는 **문자열 병합·부분 복원 검증 비용** 때문에 다음으로 미뤘다.
> 타임라인은 Windows 11에서 UI 자체가 제거돼 **넣지 않기로 확정**했다.
> Roblox는 `%LOCALAPPDATA%\Roblox` 실측으로 경로를 확정했고, 2 GB짜리 에셋 캐시를 별도 항목(기본 OFF)으로 넣었다.

| 항목 | 레지스트리 | 근거 | 결과 |
|---|---|---|---|
| ~~창 모드 게임 최적화~~ | `DirectXUserGlobalSettings` → `SwapEffectUpgradeEnable=1` | 보통 | **다음 묶음으로 보류** — 게임이 문자열을 다시 쓰면 부분 복원이 어긋날 수 있어 별도 설계 필요 |
| 키보드 지연 | `HKCU\Control Panel\Keyboard` → `KeyboardDelay=0` | 낮음 | ✅ `reg.keyboard.delay` (키 반복에만 적용, 툴팁 명시) |
| 사전 설치 앱 재설치 차단 | `ContentDeliveryManager` → 3개 값 | 보통 | ✅ `reg.preinstalled.apps` (로그오프 후 적용) |
| ~~타임라인 끄기~~ | `ExplorerAdvanced` → `EnableActivityFeed=0` | — | ❌ **넣지 않음** — Windows 11에서 타임라인 UI 제거. `reg.activity`가 이미 활동 기록 전송을 끈다 |

**DLSS 프레임 생성 주의**: 우리 앱은 HAGS를 켜는 방향이라 FG 요구 조건과 충돌하지 않는다. `SwapEffectUpgradeEnable`을 **끄는 항목은 만들지 않는다**. 루티미제 1.8.2가 이 문제로 긴급 패치를 낸 사례가 있다.

### C-1. Roblox 캐시 (실측 확정) ✅

이 PC(`%LOCALAPPDATA%\Roblox`) 실측:

| 경로 | 크기 | 판단 |
|---|---|---|
| `rbx-storage` | **2,049 MB / 22,603개** | 에셋 캐시 → 별도 항목, **기본 OFF** (재다운로드 비용 큼) |
| `Versions` | 781 MB / 2개 버전 | 설치본 → **제외** (지우면 실행 불가) |
| `Downloads` | 241 MB / 21개 | 설치 파일 → 기본 ON |
| `OTAPatchBackups` | 34 MB | 패치 백업 → 기본 ON |
| `logs` | 1.7 MB | 로그 → 기본 ON |
| `LocalStorage` | 0.2 MB | 게임별 로컬 설정 → **제외** |
| `%TEMP%\Roblox` | 14.7 MB | 이미 `temp.user`(사용자 임시 파일)에 포함 → **중복 집계 방지 위해 제외** |
| `rbx-storage.db` | 94 MB | 루트에 있어 대상 밖. 캐시 eviction을 전제로 설계돼 있어 비워도 동작한다 |

---

## v7-D — 선택

### D-1. Ultimate 전원 옵션

- `powercfg -duplicatescheme e9a42b02-d5df-448d-aa00-03f14749eb61` 로 옵션 생성 후 활성화
- **적용 전 현재 활성 GUID를 저널에 저장**해야 복원 가능. GUID는 PC마다 새로 생성된다
- 데스크탑 전용. 노트북은 배터리 소모 문제로 제외

### D-2. 네트워크 공유 진단

티스토리 앱의 "프린터 공유가 안 될 때" 대응. **진단만 먼저** 제공하고, 켜기는 위험 표시 후 개별 실행.

- 확인 항목: `LanmanServer` 서비스 상태, SMB 손님 로그온(`AllowInsecureGuestAuth`), RPC 서비스, 스풀러
- 진단 결과에 원인 한 줄 + 조치 링크(설정 앱 경로)
- 자동으로 켜지 않는다. 켜기는 `경고` 등급 트윅으로 승격

### D-3. 유틸리티 공식 링크 — 제외

- 7-Zip, VLC, CrystalDiskInfo, HWiNFO 등 공식 링크 나열안은 **제외**했다. (2026-12)
- 이유: 최적화 도구가 다른 프로그램을 추천하면 제품 범위를 벗어나고, 특정 앱을 보증하는 것으로 읽힐 수 있다.
  링크가 썩거나 순위 경쟁처럼 보이는 문제도 있다.
- 사용자가 필요로 하는 정보는 각 프로그램 공식 사이트에서 직접 얻는 편이 정확하다.

### D-4. 위험도별 일괄 켜기

- 이미 프리셋이 있으나, "안전만 켜기" 같은 명시 버튼은 없다
- 루티미제 1.6.2의 위험도 배지 + 위험도별 버튼 패턴

---

## 보류 — 위험 대비 효과가 낮음

### 미사용 드라이버 패키지 삭제

- `pnputil /enum-drivers` + `/delete-driver /uninstall`
- **복구 불가**. 잘못 지우면 장치가 죽는다
- 대안: 기존 `os.dism` 검사에 `Dism /StartComponentCleanup` 안내로 충분

---

## 제외 — 만들지 않는다

| 기능 | 이유 |
|---|---|
| 레지스트리 클리너 | Microsoft 공식 비권장. 나무위키도 CCleaner 사례로 경고 |
| RAM 정리 (대기 메모리 비우기) | 체감 효과 없음, 오히려 파일 캐시 손실 |
| BitLocker 해제 | 데이터 손실·복구 키 분실 위험. **상태 검사만 유지** |
| Defender 끄기 / 검사 대행 | 기존 정책대로 전부 제외 |
| 자동 유지 관리 끄기 | 나무위키가 명시적으로 "잘못된 정보"라고 지목 |
| 타이머 해상도 조정 | 루티미제 1.6.1이 FPS 하락으로 **되돌린** 항목 |
| 프리패치 기본 선택 | 이미 기본 OFF. 유지 |

---

## 기존 항목 재점검 메모

- `reg.netthrottling`, `net.nagle`은 `근거 낮음/보통`으로 표시되어 있으나 기본 프리셋에 포함되어 있다. 루티미제 1.8.1의 "효과 없는 네트워크 설정 정리"와 같은 방향으로 **프리셋에서 빼는 것**을 검토.
  - ✅ **완료**: `표준 적용`에서 제외했다. 카드에는 `표준 프리셋 제외`로 표시되고, `전체 적용`과 개별 토글로는 켤 수 있다.
- 적용 여부 표시가 실제 시스템 값 재조회로 판정되는지 점검. (값 캐시가 아니라 레지스트리 재읽기)
  - ✅ 확인: `RegistryTweak.CheckAsync`가 매번 레지스트리를 읽는다. 자가 점검(`--self-test`)이 이 경로를 왕복 검증한다.
- 정리 대상 기본 선택 기준을 README에 문장으로 명시: "지워도 불편이 없는 항목만 기본 선택".
  - ✅ README 파일 정리 절에 명시되어 있다.

---

## 참고: 루티미제 공지에서 확인한 사실

| 버전 | 우리에게 의미 있는 내용 |
|---|---|
| 1.6.1 | 타이머 설정으로 FPS 하락 → 기본값 복원. **타이머 항목을 넣지 않는 근거** |
| 1.6.2 | 창 모드 게임 최적화, 키보드 지연, 사전 설치 앱 차단, 타임라인. 위험도 배지 + 위험도별 켜기 |
| 1.8.1 | 정리 7종 추가, "건너뛴 용량" 표시, 검사 3종(램 싱글 채널·필터 키·HVCI 대기), 효과 없는 네트워크 설정 정리 |
| 1.8.2 | DLSS FG 설정 자동 복구 패치. **FSE 계열 항목의 위험 사례** |
| 1.8.6 | 다국어(한/영/일/중) + 로고. 우리 앱은 한국어 단일 유지 |

---

## 참고: 타사 제품 업데이트 조사 (2026-12)

외부 제품 5종의 릴리스 노트·변경점을 보고 우리 앱에 적용할 점을 정리했다.

| 제품 | 확인한 버전/시점 | 업데이트 성격 |
|---|---|---|
| CCleaner | 7.14 (2026-11-18), 7.9~7.14 | 월 1회. Software Updater 실패 수정, Performance Optimizer Sleep/Wake **최신 스캔 재확인**, Duplicate Finder 다중 드라이브 크래시, **최소 창 레이아웃**, 다크 테마 아이콘 |
| IObit Advanced SystemCare | 20.0.1.256 (2026-10-16), 20 메이저 2026-09 | 연 1회 메이저. Custom Clean(대형/중복/정크), 다중 모듈 스캔, 네트워크·디스크 온도 모니터, DB 확장, 37개 언어. 출시 후 Performance Monitor 위젯 버그 |
| Ashampoo WinOptimizer | 27.00.05 (2024-11), 최신 28 | 30+ 모듈, Backup Manager, Crash Analyzer, Profile Booster, Live-Tuner. 레지스트리·우선순위 조정 위험 |
| HiBit Uninstaller | 최근 | 앱 제거·잔여물·강제 제거·일괄 제거. 레지스트리 클리너 포함 |
| Microsoft PC Manager | 최근 | 원클릭 정리, 큰 파일, 상태 검사(Defender), 팝업 차단, RAM 부스트 |

### 배울 점 (우선순위)

1. **정리 정의 파일 분리** — 브라우저·앱 캐시 경로는 앱 릴리스 없이 늙는다.
   - `definitions.json` + 스키마 검증 + 정의 버전 표시
   - 원격 로드는 **읽기 전용 데이터만**, 코드 실행 금지
2. **큰 파일 찾기(읽기 전용)** — 경쟁 제품의 기본 기능. 삭제는 사용자가 탐색기에서.
3. **네트워크 속도 모니터** — 대시보드에 업/다운 속도 추가.
4. **Crash Analyzer식 요약** — 이벤트 로그/WHEA를 "원인 한 줄"로 보여주기.
5. **적용 전 최신 상태 재확인** — CCleaner의 Sleep/Wake 교훈. 시작프로그램·서비스 토글 전에 현재 상태를 다시 읽기.
6. **최소 창 레이아웃** — 이미 수정. 150% 배율까지 확장 검토.
7. **변경 이력/백업 UI** — Ashampoo Backup Manager처럼 저널을 화면으로 보여주기.

### 피할 점

- 레지스트리 클리너, RAM 릴리스, 드라이버 자동 업데이트, 프로세스 우선순위 부스트
- 자동 삭제(Auto-Clean) 기본 ON, 번들/구독 유도, AI 최적화 마케팅
- SSD에 Defrag

### 참고 자료

- CCleaner 7.14 릴리스 노트·버전 기록 (2026-11-18)
- IObit ASC 20 프레스 릴리스(2026-09-09), 20.0.1.256 체인지로그(2026-10-16)
- Ashampoo WinOptimizer 27 제품 정보(27.00.05)
- HiBit Uninstaller, Microsoft PC Manager 공식 페이지

---

## v2.0.1 — 복원 기록 없는 항목 끄기 (릴리스 완료)

- **개별 복원**: 기록이 없어도 Windows 기본값을 아는 항목은 확인 후 기본값으로 되돌려 끌 수 있음
- **전체 복원**: 기록이 없는 항목은 Windows 기본값, 알 수 없는 항목은 건너뜀
- **지원 범위**: 레지스트리·서비스·전원 관리 옵션·최소 프로세서 상태(0/5)·텔레메트리 작업·복합 항목·셸 메뉴
- **미지원**: 나머지 전원 세부 설정 4종 (원래 값을 알 수 없어 Windows 설정에서 직접 변경)
- **확인 창**: 기본값으로 바뀔 수 있음을 안내, 기본 버튼 `아니요`
- 테스트 **367개** (Core 310 · App 57)
- 릴리스 자산: `artifacts/Optimizer-v2.0.1.exe` (67,612,746 bytes), SHA256 `F4DAA751…`, 빌드 커밋 `2c0c664`
- 릴리스 노트: [`docs/RELEASE-NOTES-v2.0.1.md`](RELEASE-NOTES-v2.0.1.md)
- 태그: `v2.0.1`
- GitHub 릴리스: https://github.com/kjg819/optimizer-windows/releases/tag/v2.0.1

## v2.0.0 — 마무리 릴리스 (릴리스 완료)

- **백그라운드 앱 기능 제거** (목록·일시중지·종료·참고 등급·테스트)
- **저널 공유**: 화면별 `JournalStore`를 앱 전역 싱글턴으로 통합
- **저널 안전성**: IO 오류 시 백업하지 않고 기존 기록 유지, 저장 실패 시 변경 중단
- **중복 실행 방지**: 권장·표준 버튼 `CanExecute`/`IsEnabled`
- **관리자 재시작**: 뮤텍스 예외 처리 + 재시작 4초 재시도
- **경로 보호**: 정션·심볼릭 링크 루트 거부, 실제 경로 기준 보호 검사, 캐시 `..` 검증
- **소유권 메뉴**: 고정 도우미 스크립트로 따옴표 주입 방지
- **임시 파일 보호**: `%TEMP%` 정리에서 24시간 이내 파일과 `.net` 폴더 제외
- **다이얼로그 크기**: 작업 영역 안으로 제한 + 축소 후 위치 보정
- **닫기 확인**: 화면을 옮겨 다녀도 진행 중인 작업이 있으면 확인
- **정리 취소**: 부분 결과를 유지하고 취소 상태로 안내
- **정리 성능**: 정리 후 불필요한 재스캔 제거
- **로그·종료**: 로그 버퍼링·일일 정리, 종료 시 진행 작업 취소
- **안정성**: 크래시 로그 XPath 폴백, 시작프로그램 로드 재시도
- **UI 정리**: 최소 창 크기 900×420, 매니페스트 버전, 검색 버튼 터치 영역
- **CI**: 대화상자 렌더 스모크, Dependabot
- **입력 값 형식**: 키보드 반복 지연을 문자열(REG_SZ)로 수정
- **텔레메트리 복원**: 실패한 작업의 저널만 남겨 재시도 가능
- **대시보드 갱신**: 모니터 해상도·작업 영역 주기적 갱신
- **설정 보호**: 손상 JSON `.bad` 백업, IO 오류 시 덮어쓰지 않음
- **콘솔 인코딩**: powercfg·DISM 출력 OEM 코드 페이지 처리
- **스캔 안전성**: 정션·오프라인 파일 제외, 하드링크 중복 제거
- **확인 창 통일**: 개인 설정·복원 지점·시작프로그램 확인을 앱 스타일로 통일
- **시스템 테마**: `system` 테마가 OS 변경을 실시간 반영
- **테스트 도구**: xunit v3, `--self-test-ids`·`--self-test-admin`, VM 통합 스크립트
- **표시·접근성**: MB 소수 표시, 제목 표시줄·대화상자 버튼 이름·툴팁·포커스
- **Nagle 복원**: 비활성화된 어댑터도 저널 기록으로 복원
- **전원 계획**: 적용 시 계획 GUID를 기록해 다른 계획과 분리 복원
- **크래시 로그**: 이벤트 로그를 기간 XPath로 조회
- **복원 지점**: 실패 시 서비스 설정을 임의로 바꾸지 않고 시스템 보호 복구
- **32비트 시작**: `WOW6432Node` Run 키와 `StartupApproved\Run32` 지원
- **예외 잠금**: 일괄 작업 중 예외에도 항목이 '처리 중'으로 남지 않음
- **레지스트리 복원**: 빈 키 제거, 셸 하위 키 보존, 빈 `REG_MULTI_SZ` 처리
- **업데이트 링크**: GitHub HTTPS 호스트 검증
- **경로 확인**: 파일 정리 경로 확인 비동기화
- **테마 아이콘**: 라이트/다크 테마별 Roblox·강조색
- **실행 최적화**: 단일 파일 압축·위성 리소스 한국어·BinaryFormatter 비활성 (R2R은 VM GUI 실패로 제외)
- **리소스 정리**: 위성 리소스 한국어만 포함, BinaryFormatter 비활성화
- **CI 검증**: `--self-test` + WPF 렌더 스모크, 태그·csproj 버전·`ProductVersion` 대조
- **테스트 보강**: 저널 동시성, AsyncRelayCommand, Main·Dashboard·Startup·Personalize·RestorePoint
- **의존성 감사**: 테스트 SDK·xUnit·coverlet 최신화, 취약 패키지 0
- **소스 정리**: 미사용 XAML 키·RunOnce 값·중복 URL 래퍼 제거
- **확인창 통합**: ViewModel별 확인·경고를 `DialogService`로 통합
- **커버리지**: CI에서 XPlat Code Coverage 수집·아티팩트 업로드
- **VM E2E**: 실제 `%TEMP%` 정리·시작프로그램 끄기 UI 자동화 PASS
- **성능 최적화 정렬**: 카테고리 안에서 권장 → 주의 → 위험
- **노트북 해상도 대응**: 작은 화면에서 사이드바·여백 축소, 최소 창 크기 900×420
- **접근성 정리** (초기 포커스, AutomationId, 툴팁)
- **문서 개수 자동 점검** 테스트 (README ↔ 카탈로그, CI 실패)
- 최종 정리: 죽은 코드·오래된 문구 제거, 버전 2.0.0
- 테스트 **362개**
- 준비 자산: `artifacts/Optimizer-v2.0.0.exe` (67,611,083 bytes), SHA256 `A5BEDC67…`, 빌드 커밋 `4c303f6`
- 릴리스 노트: [`docs/RELEASE-NOTES-v2.0.0.md`](RELEASE-NOTES-v2.0.0.md)
- 태그: `v2.0.0`
- GitHub 릴리스: https://github.com/kjg819/optimizer-windows/releases/tag/v2.0.0
- 이후 **프로젝트 잠정 중단**: 재개 시에도 새 기능 없음, 버그·보안 수정만

## v1.9.0 — 백그라운드 앱 관리 + 진단 보강 (릴리스 완료)

- 태그: `v1.9.0`
- 릴리스: https://github.com/kjg819/optimizer-windows/releases/tag/v1.9.0
- 자산: `Optimizer-v1.9.0.exe` (72,936,426 bytes)
  - SHA256 `FFDFEB837846C31351542166F55FE19BB1F2D2258CE631B51D625FCBD6F56334`
  - 빌드 커밋 `92e6d2a`, 태그 커밋 `b2c5410`
- 성능 최적화 화면에 **백그라운드 앱** 다이얼로그 추가
  - 창 없는 사용자 앱만, 메모리 순. 시스템·보안·안티치트·Store 제외
  - **앱 이름으로 묶기** (프로세스 여러 개 → 1줄, 메모리 합계)
  - **종료 참고 등급** (업데이터·리포터 / 브라우저·런처·메신저 / 동기화·보안·주변기기)
  - **일시중지·재개** (`NtSuspendProcess`, 모든 인스턴스, PID 재사용 확인)
  - 개별 확인 후 종료, **일괄 종료 없음**, 저널 기록 없음
  - 앱 종료·비정상 종료 시 남은 일시중지 자동 재개
- **게임 모드·자동 일괄 종료·서비스 중지·RAM 정리는 넣지 않음** (효과·위험)
- 시스템 검사에 **끊김 찾기** 추가
  - 공유기·KT DNS·Cloudflare 동시 핑, 30/60/120초, 끊긴 시각 로그 저장
  - PC·공유기 / 통신사 / 특정 서버 구간 판정, 읽기 전용
- 크래시 목록에 **블루스크린 코드 해설** (26개)
- 시작프로그램 **의심 경로 표시** (임시·다운로드·드라이브 루트)
- 모니터 주사율 검사를 **EnumDisplaySettings 실제 지원 모드** 기준으로 보강
- 테스트 **355개**
- 준비 자산: `artifacts/Optimizer-v1.9.0.exe` (72,936,426 bytes), SHA256 `FFDFEB83…`, 빌드 커밋 `92e6d2a`
- 릴리스 노트: [`docs/RELEASE-NOTES-v1.9.0.md`](RELEASE-NOTES-v1.9.0.md)

## v1.8.0 — App 계층 테스트 + 선택한 항목만 보기 (릴리스 완료)

- 태그: `v1.8.0`
- 릴리스: https://github.com/kjg819/optimizer-windows/releases/tag/v1.8.0
- 자산: `Optimizer-v1.8.0.exe` (72,901,022 bytes)
  - SHA256 `6CB8654AA61C875DB881CA3E0E2058416BCCBA9807C942BB93E0426261FD533C`
  - 빌드 커밋 `aa0e3bb`, 태그 커밋 `dd48274`

- 파일 정리에 **`선택한 항목만`** 토글 추가 (선택 변경 시 목록 즉시 갱신)
- `tests/Optimizer.App.Tests` 신설 (xUnit + WPF, STA 스레드에서 뷰모델만 생성)
- 검사 검색·필터·초기 문구, 중복/재시작 표시 문자열, 테마 해석, 설정 정규화, 선택 필터 검증
- Core 237 + App 30 = **267개**
- CI가 솔루션 전체 테스트 + 단일 파일 배포 스모크 빌드 실행
- 자가 점검: 이미 적용한 항목은 건너뛰도록 수정 (설정이 풀리던 문제)
- 준비 자산: `artifacts/Optimizer-v1.8.0.exe` (72,901,022 bytes), SHA256 `6CB8654A…`, 빌드 커밋 `aa0e3bb`
- 경량 배포판은 **제외** — 런타임 설치가 필요해 "가볍다"는 이득이 상쇄됨 (2026-12 결정)
- 릴리스 노트: [`docs/RELEASE-NOTES-v1.8.0.md`](RELEASE-NOTES-v1.8.0.md)

## v1.7.0 — 중복 파일 찾기 (릴리스 완료)

- 태그: `v1.7.0`
- 릴리스: https://github.com/kjg819/optimizer-windows/releases/tag/v1.7.0
- 자산: `Optimizer-v1.7.0.exe` (72,900,441 bytes)
  - SHA256 `490C66D63FA073382C7C20F0A8B209DC6E43006E1CC574C2728874C3AE25AD8E`
  - 빌드 커밋 `5d8249f`, 태그 커밋 `09204fa`

- 파일 정리에 **중복 파일** 추가 (읽기 전용)
  - 크기 1차 필터 + SHA-256 해시, 최소 크기 1/10/100MB
  - 결과: 그룹·절약 가능 용량·경로, `폴더 열기`·`목록 복사`
  - 삭제 없음, 시스템 폴더·재분석 지점 제외, 30만 파일 상한
- 테스트 **229개**, VM에서 같은 크기·다른 내용 파일 제외 확인
- 준비 자산: `artifacts/Optimizer-v1.7.0.exe` (72,900,441 bytes), SHA256 `490C66D6…`, 빌드 커밋 `5d8249f`
- 릴리스 노트: [`docs/RELEASE-NOTES-v1.7.0.md`](RELEASE-NOTES-v1.7.0.md)

## v1.6.0 — 시스템 파일 복구 + 네트워크 공유 진단 (릴리스 완료)

- 태그: `v1.6.0`
- 릴리스: https://github.com/kjg819/optimizer-windows/releases/tag/v1.6.0
- 자산: `Optimizer-v1.6.0.exe` (72,889,885 bytes)
  - SHA256 `E3652CD0BC2D3FC9CAB39021281153C1738D87E5E5D01037DEAC8876A87CFAFC`
  - 빌드 커밋 `b4a73c4`, 태그 커밋 `2eb23c0`

- 시스템 검사 화면에 **시스템 파일 복구** 카드 추가
  - `DISM /Online /Cleanup-Image /RestoreHealth`, `SFC /scannow`
  - 관리자 권한 필요, 5~30분, 확인 창 기본 `취소`
  - 경과 시간·현재 출력 표시, 결과 요약, 원본 로그 저장
- **네트워크 공유 진단** 추가 (읽기 전용 7항목)
  - 서비스 5종, SMB 손님 로그온, 공유 방화벽 규칙
  - 결과 창에서 `정상/주의/문제/확인 불가` + `설정 열기` 링크
- 결과 파서: 한국어·영어 메시지, 오류 코드(0x…), 재시작 필요(3010)
  - SFC는 UTF-16LE, DISM은 OEM 코드 페이지로 출력 → 각각 맞춰 읽음
- 테스트 **225개**, VM SFC 실측 75.8초 통과
- 준비 자산: `artifacts/Optimizer-v1.6.0.exe` (72,889,885 bytes), SHA256 `E3652CD0…`, 빌드 커밋 `b4a73c4`
- 릴리스 노트: [`docs/RELEASE-NOTES-v1.6.0.md`](RELEASE-NOTES-v1.6.0.md)

## v1.5.0 — 편의성 (검색·단축키·테마) (릴리스 완료)

- 태그: `v1.5.0`
- 릴리스: https://github.com/kjg819/optimizer-windows/releases/tag/v1.5.0
- 자산: `Optimizer-v1.5.0.exe` (72,877,613 bytes)
  - SHA256 `5C223AC230E679398B529E140E70C9AD55A000CFA3E6DD37B1663FE311C6FA6C`
  - 빌드 커밋 `32397d7`, 태그 커밋 `d8e1479`

- 파일 정리에 **검색창** 추가 — 이름·설명 검색, 분류 태그 숫자도 함께 줄어듦
- **테마** 추가 — 다크 · 라이트 · 시스템 설정 따르기 (즉시 적용)
- 재시작 안내를 `PC 재시작 필요 N개`로 바꾸고 **자세히 보기**(항목 목록) + 재확인 창 추가
- `재부팅 대기` 검사 오탐 수정 — Windows가 예약한 임시 파일 삭제는 무시
- 큰 파일·폴더 용량 스캔 **약 20배/4배 빠르게** (파일당 시스템 호출 제거 + 병렬 큐)
- 폴더 용량에 **뒤로 가기** 추가 (`← 뒤로`, `Alt+←`, `Backspace`)
- 대시보드 실시간 갱신을 **화면에 있을 때만** + 설정에서 켜기/끄기 (끄면 유휴 CPU 0ms/10s)
- **`Ctrl + 1 ~ 7`** 페이지 이동, **`F1`** 단축키 도움말 추가
- 파일 정리에서 `F5` 재스캔, `Esc` 검색어 지우기
- 검색 결과가 없을 때 안내 문구 표시
- 테스트 212개, VM 자가 점검 9/9
- 릴리스 노트: [`docs/RELEASE-NOTES-v1.5.0.md`](RELEASE-NOTES-v1.5.0.md)
- VM 결과: [`docs/VM-RESULTS-v1.5.0.md`](VM-RESULTS-v1.5.0.md)

### 다음 (v1.6.0 후보)

- 네트워크 공유 진단 (읽기 전용 6항목)
- 저널 상한·회전
- 아주 크게(1.2배) + 1024 폭 레이아웃 정리
- ViewModel 테스트 일부 추가

## v1.4.0 — 앱 캐시 5종 + 문제 해결 도구 (릴리스 완료)

- 태그: `v1.4.0`
- 릴리스: https://github.com/kjg819/optimizer-windows/releases/tag/v1.4.0
- 자산: `Optimizer-v1.4.0.exe` (72,867,386 bytes)
  - SHA256 `1E5D38E776A94D3C93D96DFA2CD822AFB6FE80243A09D33198009FE2C09F2927`
  - 빌드 커밋 `7e1d3bd`, 태그 커밋 `8a6caaf`

- 파일 정리 32 → **37개**: `cache.vscode`, `cache.office.diag`, `cache.java`, `cache.vlc`, `cache.teamviewer.logs`
  - 모두 낮음 위험·기본 ON, 실행 중인 파일은 기존 엔진이 건너뜀
  - TeamViewer는 로그 파일만(`TeamViewer*_Logfile*.log`), 연결 기록(MRU)·설정 파일은 제외
- 정의 버전 `2026.12.2`
- 페이지 파일 검사(`storage.pagefile`) 표시 개선
  - `시스템 관리 / 사용자 지정 N MB / 없음` 표시
  - 사용자 지정 최대 크기 합이 1GB 미만일 때만 경고, 고정 크기 트윅은 추가하지 않음
- GPU 드라이버 검사(`gpu.driver`) 표시 개선
  - `NVIDIA GeForce RTX 5070 · 621.47 · 2026-11-28 (13일 전)` 형태로 모델·버전·날짜 표시
  - NVIDIA는 공개 버전으로 변환, AMD·Intel은 Windows 표기 유지
  - 전용 메모리가 큰 외장 GPU를 선택 (내장 그래픽이 먼저 잡히던 문제 수정)
  - 조언을 "문제가 없으면 유지"로 바꾸고, 1년 초과는 `참고`로만 표시
- 정리 카드 아이콘의 **외부 요청 제거** — favicon(Google) 대신 설치된 exe 아이콘 → 내장 브랜드 로고 10종 → 용도별 글리프 순서로 표시
- 시스템 검사 화면에 **문제 해결 도구** 추가
  - **DNS 캐시 비우기**: `ipconfig /flushdns`, 시스템 설정은 바뀌지 않음
  - **Store 캐시 초기화**: `wsreset.exe`, 설치한 앱·설정 유지
  - 둘 다 확인 창(기본 `아니요`) 후 실행, 저널·복원 지점 대상 아님
  - 둘 다 **관리자 권한 필요** — 비관리자 실행 시 버튼 비활성 + 안내 표시
- 파일 정리에 **기본 정의로 되돌리기** 추가
  - 사용자 정의 `cleanup.json`이 있을 때만 표시, `.bak`으로 백업한 뒤 삭제
  - 앱을 다시 시작하면 기본 정의 37개 적용
- 테스트 **202개**, VM 자가 점검 **9/9 PASS**
- 릴리스 노트: [`docs/RELEASE-NOTES-v1.4.0.md`](RELEASE-NOTES-v1.4.0.md)
- VM 결과: [`docs/VM-RESULTS-v1.4.0.md`](VM-RESULTS-v1.4.0.md)
- 준비 자산: `artifacts/Optimizer-v1.4.0.exe` (72,867,386 bytes)
  - SHA256 `1E5D38E776A94D3C93D96DFA2CD822AFB6FE80243A09D33198009FE2C09F2927`
  - 빌드 커밋 `7e1d3bd`

## v1.5.0 — 계획 (네트워크 공유 진단)

### 1. 네트워크 공유 진단 (읽기 전용)

"프린터·폴더 공유가 안 된다" 문의의 원인을 6가지로 좁혀 보여준다. **켜기 버튼은 넣지 않는다.**

| 검사 | 값 | 판정 |
|---|---|---|
| 서버 서비스 | `LanmanServer` 상태 | 중지 → 문제 |
| 워크스테이션 | `LanmanWorkstation` 상태 | 중지 → 문제 |
| SMB 손님 로그온 | `AllowInsecureGuestAuth` | 켜짐 → 주의(보안) |
| 인쇄 스풀러 | `Spooler` 상태 | 중지 → 프린터 공유 불가 |
| 네트워크 검색 | `Function Discovery` 2종 | 중지 → 목록에 안 보임 |
| 방화벽 규칙 | 파일 및 프린터 공유 그룹 | 차단 → 문제 |

- 버튼은 `설정 열기`(`ms-settings:`)만. 서비스 시작은 저널과 충돌하므로 제외
- 검증: VM에서 서비스를 임시 중지/복구하며 6가지 판정 변화 확인

### 2. 잔손질

- 검사 화면 상단 배너의 `관리자 권한으로 재시작` 버튼 제거 → 사이드바 버튼으로 일원화
- 문서 드리프트 정리(`VM-TESTING.md` 기준·`DEVELOPMENT.md` 이력)

### 3. 구조 정리 (완료: v1.4.0)

- 정리 선택 규칙을 `CleanupSelection`으로 추출 — 프리셋·개수 계산을 단위 테스트로 고정
- 승격 재시작을 `ElevationService`로 통합
- `SystemCheckCatalog`의 조회·판정 도우미를 partial 파일로 분리

## v1.3.0 — 릴리스 (2026-12-11)

- 태그: `v1.3.0`
- 릴리스: https://github.com/kjg819/optimizer-windows/releases/tag/v1.3.0
- 자산: `Optimizer-v1.3.0.exe` (72,853,744 bytes)
  - SHA256 `6A39FE49D15C1E4635C23A4D58ACBD20812ABE6AF7367A9C948B42B49BB8058D`
  - 빌드 커밋 `bb0932e`
- 단위 테스트 **141개**, VM 자가 점검 **9/9 PASS**, VM 결과 [`docs/VM-RESULTS-v1.3.0.md`](VM-RESULTS-v1.3.0.md)
- 릴리스 노트: [`docs/RELEASE-NOTES-v1.3.0.md`](RELEASE-NOTES-v1.3.0.md)
- README의 릴리스 노트 링크를 v1.3.0으로 교체

## v1.3.0 — 휴지통 삭제 경고 (완료)

- 휴지통은 기존처럼 **기본 선택 ON** 유지 (사용자 결정)
- 휴지통이 선택된 상태로 정리하면 확인 창에 **영구 삭제 경고** 표시
  - 대상 용량·파일 수, "Windows의 '삭제 취소'로도 되돌릴 수 없음" 안내
  - 확인 버튼 문구를 `휴지통 포함 삭제`로 바꿔 일반 정리와 구분
- 문구는 `CleanupSummary.BuildRecycleBinWarning`으로 분리해 테스트 3개 추가 (전체 141개)

## v1.3.0 — 시스템 검사 고치기 확인 (완료)

- 검사 카드의 `고치기` 실행 전 **확인 다이얼로그** 추가
- 동작 이름·설명·현재 상태·권장 조치·관리자 권한·되돌리기 가능 여부 표시
- 기본 버튼은 `취소` — Enter로 실수 실행 방지
- 문구는 `CheckFixPrompt`로 분리해 테스트 2개 추가 (전체 138개)

## v1.3.0 — 업데이트 알림 (완료)

- 루티미제 후보 46개 검토 메모: [`docs/LUTIMIZE-CANDIDATES.md`](LUTIMIZE-CANDIDATES.md)
- BleachBit 참고 정리 후보: [`docs/BLEACHBIT-CANDIDATES.md`](BLEACHBIT-CANDIDATES.md)
- Sysinternals(Autoruns·Process Explorer) 참고 후보: [`docs/SYSINTERNALS-CANDIDATES.md`](SYSINTERNALS-CANDIDATES.md)
- 참고 프로젝트 4종(Winhance·optimizerDuck·WinUtil·BleachBit): [`docs/REFERENCE-PROJECTS.md`](REFERENCE-PROJECTS.md)
- Reddit 최적화 가이드 2건 평가: [`docs/REDDIT-GUIDE-REVIEW.md`](REDDIT-GUIDE-REVIEW.md)

- GitHub Releases API로 최신 버전 확인 (읽기 전용)
- 24시간 캐시, 시작할 때 자동 확인 ON/OFF
- 새 버전이 있으면 제목 표시줄 **`새 버전`** 배지 + 시작 시 짧은 안내
- 배지 클릭 → 릴리스 페이지 열기. 자동 다운로드·설치 없음
- 설정 → 정보에서 `지금 확인`·`릴리스 열기`·자동 확인 설정
- 테스트 6개 추가 (버전 비교·태그 파싱·캐시 없이 API 응답 파싱)

## v1.2.0 릴리스 (2026-12-11)

- 태그: `v1.2.0`
- 자산: `Optimizer-v1.2.0.exe` (72,845,546 bytes)
- SHA256: `EAAA3952D3710EEDDE95E3801B162C0FECE6D1E205856D55A1667499FBAFC5F7`
- 빌드 커밋: `67efdbd`
- 테스트 130개 · CI success · VM 자가 점검 9/9

### 정리 정의 파일 분리 (완료)

- `cleanup.json` + `cleanup.schema.json` (JSON Schema 2020-12)
- 기본 정의는 exe에 포함, 사용자 정의는 `%LOCALAPPDATA%\Optimizer\definitions\cleanup.json`
- `JsonSchema.Net 9.7.1`(MIT)로 스키마 검증, 실패 시 기본 정의로 폴백 + 화면 경고
- 화면에 `정의 v<버전> · 기본/사용자` 표시, `정의 파일 열기` 버튼
- 경로 안전: `..`·와일드카드·드라이브 루트·보호된 시스템/사용자 루트 거부
- 리졸버: paths, webview2, steam-appcache, steam-shadercache, nvidia-downloader, recycle
- 테스트 96개 (정의 로드·폴백·중복 ID·리졸버)
- 남은 v1.2.0 후보: 큰 파일 찾기, Crash Analyzer 요약

### 큰 파일 찾기 (완료)

- 파일 정리 화면 → `큰 파일` 버튼 → 읽기 전용 다이얼로그
- 드라이브 선택, 최소 크기(50 MB~1 GB), `Windows 폴더 포함` 옵션
- 상위 200개, 크기 내림차순, 진행률·취소, 탐색기에서 열기·경로 복사
- 시스템 폴더(기본 제외)·재분석 지점·페이징 파일은 건너뜀
- 테스트 5개 추가 (필터·정렬·상위 N·취소·진행률)

### Crash Analyzer 한 줄 요약 (완료)

- 대시보드 `최근 크래시` 카드: 최근 7일 최신 원인 + 건수
- `이벤트 보기` 다이얼로그: 시간·출처·요약·상세, `이벤트 뷰어` 열기
- 분류: Kernel-Power 41, WER 1001(블루스크린 코드), WHEA, Application Error 1000, .NET Runtime 1026, Application Hang 1002
- 읽기 전용. 이벤트 로그를 읽지 못하면 카드에 안내
- 테스트 8개 추가 (분류·무예외)

### 폴더 용량 분석 (완료)

- 파일 정리 → `폴더 용량` 버튼
- 선택한 폴더의 바로 아래 하위 폴더별 **재귀 용량·파일 수·비율** 표시
- 하위 폴더를 **병렬(최대 4개)**로 스캔해 속도 개선
- 폴더 **더블클릭**으로 안쪽 분석, `상위로`, `폴더 선택`
- 읽기 전용, 진행률·취소, 접근 불가 폴더·재분석 지점 건너뜀
- `FolderSizeScanner` + 테스트 4개 (집계·정렬·상위 제한·취소)

### 정리 실패 다시 시도 (완료)
- 실패 카드에 **`다시 시도`** 버튼
- 실패한 대상만 다시 실행 (사용 중 프로그램을 닫은 뒤 즉시 재시도)
- 사용 중·권한 없음·기타 오류만 재시도 대상으로 기록, Windows 보호 파일만 남으면 버튼 숨김
- 재시도 후 실패 요약·파일별 상세를 자동 갱신
- 테스트 1개 추가 (잠금 해제 후 재시도 성공)

### 로그 보관 정책 (완료)

- 보관 기간 30일 → **7일**
- 로그 폴더 전체 **최대 5 MB**, 초과 시 오래된 파일부터 정리
- 날짜별 로그뿐 아니라 **자가 점검 로그(`self-test-*.log`)** 도 함께 정리
- 정리 실패는 무시하고 다음 실행에서 재시도
- 테스트 3개 추가 (기간·용량·없는 폴더)

### 설정 창 (완료)

- 제목 표시줄 톱니 아이콘 또는 `Ctrl+,`로 열기
- **일반**: 시작 화면(마지막 페이지 / 대시보드), **글자 크기(작게 · 보통 · 크게 · 아주 크게)**, **창 위치 기억(기억함 / 안 함 · 위치 초기화)**, 창 크기 프리셋(최소 1024×480 · 기본 1240×780 · 넓게 1440×900 · 자동 권장), 시작 크기(마지막 크기 / 자동 권장)
  - 글자 크기는 `Themes/FontSizes.xaml`의 DynamicResource 값을 런타임에 갱신해 앱 전체에 즉시 적용
  - `AppSettings`에 `WindowLeft`, `WindowTop`, `RememberWindowPosition` 추가
  - 저장된 위치가 현재 모니터 작업 영역 밖이면 시작 시 자동 보정
  - 디스플레이 설정이 바뀌면 실행 중에도 작업 영역 안으로 재보정
  - 글자 크기 단축키 `Ctrl + +` / `Ctrl + -` / `Ctrl + 0`
  - 자동 권장: `MonitorFromWindow` + `GetMonitorInfo` + PerMonitorV2 DPI로 **현재 창이 있는 모니터**의 작업 영역을 감지하고, 85%(최대 1920×1200)로 계산
  - 설정 창에 `감지된 모니터: 1920 × 1080 · 작업 영역 1920 × 1032`, `자동 권장 크기: 1632 × 877` 표시
  - 대시보드 `시스템 정보`에도 모니터 해상도·작업 영역 표시
  - `AppSettings`에 `StartSize` 추가
- **로그**: 보관 기간(3/7/14/30일), 최대 용량(2/5/10/20 MB), 지금 정리·폴더 열기
- **정보**: 버전·빌드, 데이터·설정·로그 폴더, GitHub·최신 릴리스·오픈소스 고지, 설정 초기화
- `AppSettings`에 `StartPage`, `LogRetentionDays`, `LogMaxBytes` 추가 + 범위 보정
- 테스트 3개 추가 (설정값 보정·기본값)

