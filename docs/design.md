# Optimizer — Windows 게이밍 PC 최적화 앱 설계서

> 참고 제품: Lutimize (lutimize.com) — 기능 구성만 참고, 브랜드/문구/이미지/에셋 복제 금지
> 상태: 설계 확정 (2026-11-15), 구현 미착수
> 작업 폴더: `<repo root>`
>
> **이 문서는 초기 설계 기록입니다.** 현재 기능 수·테스트 수·배포 크기는 `README.md`와 `ROADMAP.md`를 기준으로 합니다. 아래 45/47개 같은 수치는 v1 설계 당시 값입니다.

---

## 1. 제품 정의

Windows 10/11 64bit에서 **레지스트리·서비스·전원·네트워크 설정을 선언적으로 정의**해 두고,
버튼 한 번으로 적용하고 저널 기반으로 완전 복원하는 게임 성능 최적화 데스크톱 앱.

게임 파일/프로세스 메모리는 건드리지 않음 → 안티치트(배틀아이, 이지 안티치트, VAC) 비대상.

| 모듈 | 하는 일 | v1 포함 |
|---|---|---|
| 대시보드 | CPU/RAM/디스크/네트워크 실시간, 적용률 링, 시스템 정보 | O |
| 성능 최적화 | 서비스/레지스트리/전원/네트워크 항목 토글 + 일괄 적용 | O (45개) |
| 파일 정리 | 경로 스캔 → 용량 표시 → 선택 삭제 → 확보 용량 리포트 | O (47개) |
| 시작프로그램 | Run 키 + 시작프로그램 폴더 + StartupApproved | O |
| Windows 설정 | 애니메이션/투명효과/탐색기 옵션 개별 적용·되돌리기 | O |
| 복원 | 저널 역재생 + Windows 기본값 초기화 | O |
| 시스템 검사 | 무결성/디스크/보안/드라이버 체크리스트 | **보류 (v2)** |

---

## 2. 확정 결정 사항

| 항목 | 값 |
|---|---|
| 스택 | C# WPF, .NET 8 |
| 아키텍처 | MVVM (`CommunityToolkit.Mvvm`) |
| 제품/솔루션명 | **Optimizer** |
| 솔루션 | `Optimizer.sln` |
| 프로젝트 | `Optimizer.App` (WPF), `Optimizer.Core` (엔진), `Optimizer.Core.Tests` |
| 네임스페이스 | `Optimizer`, `Optimizer.Core.*` |
| 실행 파일 | `Optimizer.exe` — 단일 파일, **self-contained** (클린 PC 실행 보장) |
| 권한 | 매니페스트는 `asInvoker`. 관리자 권한 없으면 읽기 전용 모드, 시스템 변경 시 앱이 스스로 승격 요청(M2) |
| 데이터 경로 | `%LOCALAPPDATA%\Optimizer\` → `logs\`, `journal\`, `settings.json` |
| 단일 인스턴스 | 뮤텍스 `Optimizer.SingleInstance` |
| 배포 목표 | 개인 사용 + 지인 배포. **로그인/HWID/결제 서버 없음** |
| 시스템 복원 지점 | 포함, **기본 ON** (적용 전 WMI `SystemRestore.CreateRestorePoint`) |
| 시스템 검사 | 보류 — v1 사이드바에서 제외 |
| 디자인 | 자체 다크 테마, 링 게이지. Lutimize 에셋 사용 안 함 |
| UI 언어 | 한국어 |

---

## 3. 솔루션 구조

```
최적화 프로그램/
├─ Optimizer.sln
├─ src/
│  ├─ Optimizer.App/                # WPF
│  │  ├─ app.manifest               # requireAdministrator
│  │  ├─ App.xaml / App.xaml.cs      # DI, 단일 인스턴스, 전역 예외
│  │  ├─ Themes/  Colors.xaml, Controls.xaml
│  │  ├─ Controls/ RingGauge, TweakCard, RiskBadge, StatusChip, Sparkline
│  │  ├─ Views/   MainWindow, DashboardView, OptimizeView, CleanupView,
│  │  │           StartupView, PersonalizeView, RestorePreviewDialog
│  │  └─ ViewModels/
│  └─ Optimizer.Core/
│     ├─ Tweaks/  ITweak, TweakState, TweakResult, RegistryTweak, ServiceTweak,
│     │           PowerTweak, MultiTargetTweak, CommandTweak, TweakRegistry
│     ├─ Journal/ JournalEntry, JournalStore, RestoreService
│     ├─ Cleanup/ CleanupTarget, CleanupScanner, CleanupExecutor, PathGuard
│     ├─ Startup/ StartupEntryReader, StartupEntryWriter
│     ├─ Monitoring/ SystemMonitor (성능 카운터)
│     ├─ RestorePoint/ RestorePointService (WMI)
│     └─ Infrastructure/ AdminGuard, Logger, SettingsStore, RebootState
├─ tests/Optimizer.Core.Tests/
├─ tools/publish.ps1
└─ README.md
```

---

## 4. Tweak 엔진

### 4-1. 상태 모델

```
Applied     적용값과 현재 값 일치
NotApplied  Windows 기본값과 일치
Unknown     읽기 실패(권한/키 없음) → 토글 비활성
Unavailable 이 PC에 기능 없음(예: Win11 전용) → 목록에서 흐리게
```

`Check()`는 **항상 실제 시스템을 읽어 판정**한다. 내부 캐시로 판정 금지 (앱 재시작 후에도 정확해야 함).

### 4-2. 인터페이스

```csharp
public interface ITweak {
    string Id { get; }                 // "svc.sysmain"
    string Title { get; }
    string Description { get; }
    TweakCategory Category { get; }     // Service | Registry | Power | Network
    RiskLevel Risk { get; }             // Low | Medium | High
    bool RequiresAdmin { get; }
    bool RequiresReboot { get; }
    string? EffectNote { get; }         // "효과 낮음" 등 정직성 라벨
    Task<TweakState> CheckAsync(CancellationToken ct);
    Task<TweakResult> ApplyAsync(TweakContext ctx, CancellationToken ct);
    Task<TweakResult> RevertAsync(TweakContext ctx, CancellationToken ct);
}
```

### 4-3. 어댑터

| 어댑터 | 대상 | 비고 |
|---|---|---|
| `RegistryTweak` | HKLM/HKCU 값 1개 | 값 타입 + 존재 여부까지 저장 |
| `ServiceTweak` | 서비스 StartType | 원래 시작 유형 복원 |
| `PowerTweak` | powercfg AC/DC 값 | GUID 3단 구조 |
| `MultiTargetTweak` | 여러 레지스트리 경로 동시 | NIC별 Nagle 등 |
| `CommandTweak` | netsh/bcdedit 등 | **High 위험도 전용**, 확인 다이얼로그 필수 |

### 4-4. 저널 스키마 (`%LOCALAPPDATA%\Optimizer\journal\journal-20261115-141233.json`)

```json
{
  "version": 1,
  "createdAt": "2026-11-15T14:12:33+09:00",
  "machine": { "os": "Windows 11 24H2", "build": "26100.2314" },
  "entries": [
    {
      "tweakId": "svc.sysmain",
      "adapter": "service",
      "target": "SysMain",
      "existedBefore": true,
      "valueType": null,
      "originalValue": "Automatic",
      "appliedValue": "Disabled",
      "rebootRequired": false,
      "appliedAt": "2026-11-15T14:12:35+09:00",
      "result": "Success"
    },
    {
      "tweakId": "reg.menu.showdelay",
      "adapter": "registry",
      "target": "HKCU\\Control Panel\\Desktop\\MenuShowDelay",
      "existedBefore": true,
      "valueType": "REG_SZ",
      "originalValue": "400",
      "appliedValue": "0",
      "rebootRequired": false,
      "appliedAt": "2026-11-15T14:12:35+09:00",
      "result": "Success"
    }
  ]
}
```

### 4-5. 복원 규칙 (필수)

1. `existedBefore = false` → **값 삭제** (키를 지워야 원상복구)
2. 복원은 저널 **역순**, 항목별 실패는 수집만 하고 계속 진행
3. 저널과 무관하게 **"Windows 기본값으로 초기화"** 별도 제공 (큐레이션된 기본값 테이블 사용)
4. 같은 항목 재적용 시 **최초 원래값 유지** (저널 덮어쓰지 않음)
5. 이미 `Applied`면 skip

### 4-6. 실행 규칙

- 시스템 변경은 `SemaphoreSlim(1,1)`로 직렬화
- 진행률 `IProgress<TweakProgress>` → UI 스레드 마샬링
- 1개 실패가 배치를 중단시키지 않음 → `Success / Failed / Skipped(Unknown) / RebootRequired` 집계
- 배치 전 **미리보기 다이얼로그**: 항목별 `현재값 → 적용값` diff
- 옵션(기본 ON): 적용 전 시스템 복원 지점 생성

### 4-7. 재부팅 필요 판정

```
HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending
HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired
HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\PendingFileRenameOperations
```

---

## 5. 최적화 항목

### 5-1. M2 착수 항목 15개

> 구현 시 이 PC에서 실제 기본값을 읽어 표에 기록한 뒤 코드에 반영. 아래 값은 초안.

| # | ID | 이름 | 대상 | 적용값 | 위험 |
|---|---|---|---|---|---|
| 1 | `svc.sysmain` | SysMain 끄기 | 서비스 `SysMain` | Disabled | Low |
| 2 | `svc.diagtrack` | 원격 분석 끄기 | 서비스 `DiagTrack` | Disabled | Low |
| 3 | `svc.wsearch` | 색인 서비스 끄기 | 서비스 `WSearch` | Disabled | Med |
| 4 | `svc.xbox` | Xbox 서비스 4종 | `XblAuthManager`, `XblGameSave`, `XboxNetApiSvc`, `XboxGipSvc` | Manual | Low |
| 5 | `svc.mapsbroker` | 지도 다운로더 끄기 | `MapsBroker` | Disabled | Low |
| 6 | `svc.pcasvc` | 호환성 도우미 끄기 | `PcaSvc` | Disabled | Low |
| 7 | `reg.vfx` | 시각효과 최소화 | `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects\VisualFXSetting` | `2` (DWORD) | Low |
| 8 | `reg.menu.showdelay` | 메뉴 지연 제거 | `HKCU\Control Panel\Desktop\MenuShowDelay` | `"0"` (REG_SZ) | Low |
| 9 | `reg.taskbar.anim` | 작업표시줄 애니메이션 끄기 | `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\TaskbarAnimations` | `0` | Low |
| 10 | `reg.transparency` | 투명 효과 끄기 | `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\EnableTransparency` | `0` | Low |
| 11 | `reg.startup.delay` | 시작프로그램 지연 제거 | `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize\StartupDelayInMSec` | `0` | Low |
| 12 | `reg.gamedvr` | Game DVR 끄기 | `HKCU\System\GameConfigStore\GameDVR_Enabled` + `HKCU\Software\Microsoft\Windows\CurrentVersion\GameDVR\AppCaptureEnabled` | `0` / `0` | Low |
| 13 | `reg.mmcss.games` | 게임 작업 우선순위 | `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games` → `Priority`, `GPU Priority`, `Scheduling Category`, `SFIO Priority` | `6` / `8` / `High` / `High` | Med |
| 14 | `power.highperf` | 고성능 전원 계획 | `powercfg /setactive 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c` | High performance | Low |
| 15 | `net.nagle` | Nagle 비활성 | `HKLM\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{GUID}` 각각 → `TcpAckFrequency`=1, `TCPNoDelay`=1 | MultiTarget | Med |

### 5-2. M4 추가 후보 (미확정, 총 45개까지)

- 전원: 코어 파킹 해제 `0cc5b647-c1df-4637-891a-dec35c318583`, 최소 프로세서 상태 100% `893dee8e-2bef-41e0-89c6-b55d0929964c`, PCIe ASPM 끄기 `ee12f906-d277-404b-b6da-e5fa1a576df5`, USB 선택적 절전 끄기 `48e6b7a6-50f5-4782-a5d4-53bb8f07e226`, 디스크 유휴 시간 제한 해제
- 레지스트리: `HwSchMode`(HAGS), `Win32PrioritySeparation`, `NetworkThrottlingIndex`, 썸네일 캐시 비활성, 파일 확장명/숨김 표시, 탐색기 갤러리 숨기기, 빠른 시작(`HiberbootEnabled`)
- 서비스: `TabletInputService`, `WMPNetworkSvc`, `RetailDemo`, `PhoneSvc`, `lfsvc`, `WerSvc`, `dmwappushservice`, `RemoteRegistry`
- 네트워크: TCP autotuning 조회/설정, DNS 서버 변경(사용자 입력 필요 → 별도 화면)

### 5-3. 설계상 제외 (효과 근거 약함 / 위험)

`SystemResponsiveness`, QoS 예약 대역폭(`NonBestEffortLimit`), `bcdedit useplatformclock`, 서비스 삭제, 페이지파일 비활성, 프리패치 삭제, Ultimate Performance 상시 적용.

### 5-4. 정직성 원칙

- FPS 향상 %는 **직접 실측 전 표기 금지**
- 근거 약한 항목은 `EffectNote = "효과 낮음"` 표시
- High 위험도는 기본 OFF + 명시적 확인

---

## 6. 파일 정리

### 6-1. 대상 (초안 20 / 최종 47)

| 그룹 | 경로 | 위험 |
|---|---|---|
| 사용자 임시 | `%TEMP%`, `%LOCALAPPDATA%\CrashDumps` | Low |
| 시스템 임시 | `C:\Windows\Temp`, `C:\Windows\Logs\CBS`, `C:\Windows\Minidump` | Low |
| 업데이트 잔여 | `C:\Windows\SoftwareDistribution\Download` (wuauserv 정지 필요) | Med |
| 프리패치 | `C:\Windows\Prefetch` | Med (기본 OFF) |
| 썸네일 | `%LOCALAPPDATA%\Microsoft\Windows\Explorer\thumbcache_*.db` | Med (탐색기 재시작) |
| 브라우저 | Chrome/Edge/Firefox `Cache`, `Code Cache`, `GPUCache` | Low |
| 셰이더 | `%LOCALAPPDATA%\D3DSCache`, `%LOCALAPPDATA%\NVIDIA\DXCache`, `GLCache`, `steamapps\shadercache` | Low |
| 게임 런처 | `Steam\appcache`, `Steam\depotcache`, Discord `Cache` | Low |
| 휴지통 | 드라이브별 `$Recycle.Bin` (Shell API 사용) | Low |
| 이전 설치 | `C:\Windows.old` | **High** (기본 OFF) |

### 6-2. 삭제 안전 규칙

- `%ENV%` 확장 → `Path.GetFullPath` 정규화 → **화이트리스트 prefix 검사**
- 심볼릭 링크/정션(`ReparsePoint`) 따라가지 않음
- 사용 중 파일 `IOException` → 건너뛰고 카운트
- 삭제 경로 전부 로그 기록
- **드라이브 루트, 문서/바탕화면/다운로드는 코드 레벨 차단**
- 사용자 입력 경로를 삭제 대상으로 받지 않음 (하드코딩 목록만)

---

## 7. 시작프로그램 / Windows 설정

- 읽기: `HKCU|HKLM\Software\Microsoft\Windows\CurrentVersion\Run`, `RunOnce`, 시작프로그램 폴더, `Explorer\StartupApproved\Run*`
- 토글: `StartupApproved` 값의 첫 바이트 `0x02`(사용) / `0x03`(사용 안 함) 변경 — 삭제하지 않음
- Windows 설정: 시각효과/애니메이션/투명효과/탐색기 옵션 등 개별 `적용` + `되돌리기` 버튼

---

## 8. UI 스펙

| 항목 | 값 |
|---|---|
| 창 | 1240×780, 최소 1024×680, 커스텀 타이틀바 |
| 배경 | `#0F1117` |
| 카드 | `#171A21` |
| 보더 | `#262B36` |
| 텍스트 | `#E6E9EF` |
| 서브텍스트 | `#8A93A6` |
| 강조 | `#4C8DFF` |
| 정상 / 경고 / 위험 | `#3DDC97` / `#FFB020` / `#FF5C5C` |
| 사이드바 | 220px, 5개: 대시보드 / 성능 최적화 / 파일 정리 / 시작프로그램 / Windows 설정 |
| 링 게이지 | 지름 168px, 두께 10, 애니메이션 250ms |
| TweakCard | 제목 + 부제 + 위험배지 + 상태칩 + 토글 + `?`(변경 내용·원래값·재부팅 툴팁) |
| 하단 고정바 | `N/45 적용` + `전체 적용` / `전체 복원` |

페이지 필수 상태: 로딩(스켈레톤), 스캔 중(진행률), 결과 없음, 오류(재시도), 권한 없음(승격 버튼).

---

## 9. 엣지케이스 체크리스트

1. 관리자 권한 없이 실행 → 읽기 전용 배너, 적용 버튼 비활성
2. HKLM 쓰기 실패(정책/백신) → 해당 항목만 `Failed`, 나머지 계속
3. 저널 손상 → "복원 불가, 기본값 초기화만 가능" 안내
4. 이미 적용된 항목 재적용 → skip, 저널 덮어쓰지 않음
5. 다른 값으로 재적용 → **최초 원래값 유지**
6. Windows 업데이트로 키 삭제 → `Unknown` 반환
7. 서비스 부재 → `Unavailable`
8. 앱 2개 동시 실행 → 뮤텍스 차단
9. 정리 중 파일 잠김 → 스킵 카운트 후 리포트
10. 재부팅 필요 항목 → 적용 후 상단 배너 "재부팅 필요"

---

## 10. 마일스톤

| 단계 | 내용 | 수용 기준 |
|---|---|---|
| **M1** 골격 | sln + 3개 프로젝트, `app.manifest`(requireAdministrator), 다크 테마, 사이드바 내비게이션, 5페이지 껍데기, 대시보드(링 3개 + 시스템 정보 + 1초 갱신) | `dotnet build` 성공, 실행 스크린샷, CPU 사용률이 작업관리자와 ±5% 이내 |
| **M2** 엔진 | `ITweak` + 5개 어댑터, 저널 writer/reader, 전체 복원, 복원 지점 생성, 항목 15개 등록 + 카드 UI, 미리보기 다이얼로그 | 15개 적용 → 앱 재시작 → 전부 `Applied` → 전체 복원 → 전부 `NotApplied` + 레지스트리 원값 일치 |
| **M3** 정리 | 비동기 스캔(카테고리별 용량), 체크박스 선택, 삭제 + 확보 용량 리포트 + 스킵 카운트, 드라이브 사용량 도넛 | 실제 임시파일 생성 후 스캔→삭제로 용량 감소 확인, 화이트리스트 외 삭제 0건 |
| **M4** 확장 | 항목 45개, 시작프로그램 관리, Windows 설정 화면 | 각 항목 `Check()` 상태 정확성 확인 |
| **M5** 배포 | `tools/publish.ps1` 단일 exe(self-contained), README | 다른 PC에서 실행 확인 |

### v2 후보
- 시스템 검사 54항목 (`sfc /verifyonly`, `DISM /CheckHealth`, `chkdsk /scan`, SMART, Defender 상태, 드라이버 오류 장치, 이벤트 로그, Secure Boot/TPM 등)

---

## 11. 위험 및 대응

| 위험 | 대응 |
|---|---|
| 레지스트리 오적용 | 미리보기 diff + 저널 + Windows 기본값 초기화 + 복원 지점 |
| 서비스 비활성으로 기능 상실(프린터/검색) | Med/High는 기본 OFF, 항목 설명에 부작용 명시 |
| 백신 오탐 | 코드 서명(추후), README에 예외 안내 |
| 정리 중 중요 파일 삭제 | 하드코딩 화이트리스트 + prefix 검증 + ReparsePoint 스킵 |
| FPS 수치 과장 | 실측 전 수치 표기 금지 |
