# 참고 프로젝트 4종 — Winhance · optimizerDuck · WinUtil · BleachBit (2026-12-11)

사용자가 정리한 참고 프로젝트와 우리 앱에 반영할 점을 조사한 메모입니다.
**지금은 저장만** 하고, 구현은 다음 작업에서 결정합니다.

> **라이선스 주의**: 아래 프로젝트 중 셋은 코드를 그대로 가져올 수 없습니다.
> 아이디어·UX·기능 목록만 참고하고, 코드·XML 정의·이미지는 복사하지 않습니다.
> (경로·레지스트리 키 같은 사실 정보는 독자적으로 다시 작성)

## 한눈에

| 프로젝트 | 스택 | 라이선스 | 코드 재사용 | 가장 가까운 부분 |
|---|---|---|---|---|
| **Winhance** | C# · .NET 10 · WinUI 3 | PolyForm Shield 1.0.0 | ❌ 불가 (경쟁 제품 조항) | 3층 구조(Core/Infrastructure/UI), 설정 카탈로그, Review/Apply |
| **optimizerDuck** | C# · .NET 10 · WinUI 3 | GPL-3.0 | ❌ 불가 (copyleft) | 조건(Conditions), 되돌리기(Revert), 변경 기록 |
| **WinUtil** | PowerShell · XAML | MIT | ✅ 가능 (고지 유지) | 프리셋, 선택 항목 내보내기/가져오기, 시스템 복구 순서 |
| **BleachBit** | Python · GTK | GPL-3.0 | ❌ 불가 (copyleft) | 정리 항목별 설명·미리보기 |

> Winhance는 "오픈소스"가 아니라 **소스 공개(source-available)** 라이선스입니다.
> PolyForm Shield는 **경쟁 제품에 사용하는 것을 금지**하므로, 같은 Windows 최적화 앱인 우리 프로젝트는
> 코드·자산을 복사하면 안 됩니다. 구조와 UX만 참고합니다.

## 1. Winhance — 구조가 가장 가까운 참고

- 저장소: <https://github.com/memstechtips/Winhance>
- C# / .NET 10 / WinUI 3. Windows 10·11 지원.
- `Winhance.Core`(카탈로그·모델·인터페이스) / `Winhance.Infrastructure`(레지스트리·스크립트·서비스) / `Winhance.UI`(WinUI 페이지·뷰모델)로 분리.
- 기능: Optimize(개인정보·게임/성능·업데이트·전원·소리·알림·UAC), Customize(테마·작업 표시줄·시작 메뉴·탐색기), Software Apps(WinGet), Unattend(autounattend.xml), WIMUtil, 설정 파일 저장/불러오기.

### 참고할 것
- **기능 폴더 구조**: Optimize / Customize / SoftwareApps처럼 도메인별로 카탈로그와 UI를 나눈 점
- **설정 카탈로그**: GamingAndPerformance·Privacy·Power·Notification·Sound·Update처럼 카테고리별 정의
- **설명 + 토글 + 적용 전 검토(Review)**: 위험한 변경을 한 번에 적용하지 않고 검토하는 흐름
- **설정 파일 저장/불러오기**: 새 PC에서 같은 선택을 재사용하는 UX

### 가져오지 않을 것
- WinGet 앱 설치/제거 — 우리 앱 범위 밖, 공급망·지원 부담
- UAC 알림 수준 변경, Windows Update 끄기 — 보안 위험
- Autounattend/ISO 제작 — 별도 제품 영역
- 테마·작업 표시줄·시작 메뉴 커스터마이즈 — 게임 최적화와 거리, 유지보수 부담

## 2. optimizerDuck — 조건과 되돌리기 참고

- 저장소: <https://github.com/itsfatduck/optimizerDuck> (GPL-3.0)
- C# / .NET 10 / WinUI 3. Windows 10+ x64·ARM64.
- 구조: `Domain/Optimizations`(카테고리·모델), `Domain/Conditions`, `Domain/Revert`, `Services/Optimization`, `Services/Revert`, `Services/History`, `UI/Pages`.
- 기능: 대시보드, 최적화, 블로트웨어, 디스크 정리, 예약 작업, 시작프로그램 관리, 변경 기록·되돌리기.

### 참고할 것
- **조건(Conditions)**: 노트북 여부, GPU 브랜드, RAM 용량, Windows 10/11·빌드, 서비스/레지스트리 존재 여부로 항목을 표시·숨김
  - 예: 데스크톱에만 의미 있는 전원 설정, 24H2 이상에서만 있는 기능
  - 우리 앱은 현재 `RequiresAdmin`·`RequiresReboot`만 있고 **적용 가능 조건은 없음**
- **Revert/History**: 변경 전 값과 되돌리기 단계를 데이터로 남기는 구조
  - 우리 앱의 저널·되돌리기와 같은 방향. UI 참고용
- **OperationRunner/Validation**: 적용 전 검증과 실행을 분리한 점

### 가져오지 않을 것
- 블로트웨어/AppX 일괄 제거 — 사용자 데이터·앱 손상 위험, 지원 부담
- 서비스 일괄 비활성화 — 부팅·앱 오작동 위험
- GPL 코드 복사 — 우리 MIT 프로젝트에 넣을 수 없음

## 3. WinUtil — 프리셋·복구 순서 참고

- 저장소: <https://github.com/ChrisTitusTech/winutil> (MIT)
- PowerShell + XAML GUI. 관리자 권한 필수.
- 기능: Install(WinGet), Tweaks, Config(업데이트·네트워크·winget 수리), Updates, AppX, System Repair, Preset, Import/Export, Undo All.

### 참고할 것
- **프리셋**: `config/preset.json`처럼 "Standard / Minimal / Advanced"를 ID 목록으로 정의
  - 우리 앱의 안전/표준/전체 프리셋과 같은 방향. **선택 항목 내보내기/가져오기**는 아직 없음
- **선택 항목 Import/Export**: 체크한 트윅·앱 목록을 JSON으로 저장하고 다시 불러오기
  - 시스템 상태가 아니라 **선택 목록**만 저장하므로 위험이 낮음
  - 새 PC·재설치 후 같은 구성을 적용할 때 유용
- **System Repair 순서**: `chkdsk /scan /perf` → `sfc /scannow` → `DISM /RestoreHealth`, 단계별 진행·종료 코드 처리
  - 우리 v1.4.0 DISM/SFC 설계에 참고
  - Microsoft 권장 순서는 보통 **DISM → SFC**이므로, 우리 앱은 `chkdsk /scan`(읽기 전용) → DISM → SFC로 설계
- **실패한 단계에서 멈추기**: 앞 단계가 실패하면 뒤 단계를 실행하지 않는 구조

### 가져오지 않을 것
- WinGet 앱 설치·AppX 제거 자동화 — 범위 밖, 보안·지원 부담
- Windows Update 끄기·서비스 일괄 조정 — 기존 정책과 충돌
- `Undo All` 무조건 실행 — 우리 앱은 항목별 되돌리기와 복원 지점을 유지
- PowerShell 스크립트 통째 복사 — MIT라 가능하지만, 우리 C# 구조에 맞게 독자 구현하는 편이 안전

## 4. BleachBit — 정리 UX 참고

- 저장소: <https://github.com/bleachbit/bleachbit> (GPL-3.0)
- 자세한 비교는 [`BLEACHBIT-CANDIDATES.md`](BLEACHBIT-CANDIDATES.md) 참고.
- 참고할 것: 항목별 설명, **미리보기**, 앱별 캐시 분리, 실행 중 파일 건너뛰기
- 가져오지 않을 것: Shred(완전 삭제), 여유 공간 덮어쓰기, 방문 기록·쿠키·비밀번호 삭제
- GPL이므로 cleaner XML을 복사하지 않고, 5개 앱 캐시는 독자 경로 정의로 추가

## 우리 앱에 이미 있는 것 (중복 방지)

| 기능 | 상태 |
|---|---|
| 설정 검색·카테고리 필터·위험도 필터 | 있음 |
| 안전/표준/전체 프리셋 | 있음 |
| 적용 전 미리보기 다이얼로그 | 있음 |
| 저널 기록·항목별 되돌리기 | 있음 (검사·복원 지점 화면) |
| 복원 지점 만들기 | 있음 |
| 정리 미리보기·파일 목록·실패 사유 | 있음 |
| 정리 대상별 위험 등급·기본값·효과 설명 | 있음 |

따라서 Winhance의 "토글+설명", WinUtil의 "프리셋"은 **이미 있는 방향**입니다.
새로 가져올 것은 **조건부 표시**, **선택 항목 저장/불러오기**, **기술 상세**, **복구 순서** 정도입니다.

## 다음 후보 (우선순위)

| 순위 | 후보 | 참고 | 내용 | 난이도 | 위험 |
|---|---|---|---|---|---|
| 1 | 트윅 적용 조건 | optimizerDuck | 노트북/데스크톱, Windows 빌드, GPU, 서비스 존재 여부로 "이 PC에는 해당 없음" 표시 | 중간 | 낮음 |
| 2 | 선택 항목 내보내기/가져오기 | Winhance·WinUtil | 트윅·정리 ID 목록을 JSON으로 저장, 가져올 때 미리보기 | 중간 | 낮음 |
| 3 | 기술 상세 펼치기 | Winhance | 레지스트리 경로·값 이름·현재값/기본값·관리자/재부팅·근거 | 낮음 | 낮음 |
| 4 | 시스템 복구 순서 | WinUtil | `chkdsk /scan` → DISM → SFC, 단계별 로그·종료 코드·확인 창 | 중간 | 중간 |
| 5 | 앱 캐시 5종 | BleachBit | VS Code·Office 진단·Java·VLC·TeamViewer (이미 결정) | 낮음 | 낮음 |
| 6 | 시작 항목 서명/프로세스 보기 | Sysinternals | [`SYSINTERNALS-CANDIDATES.md`](SYSINTERNALS-CANDIDATES.md) | 중간 | 낮음 |

> v1.3.0은 이미 업데이트 알림·정리 안전 패치·시스템 검사 수정으로 충분히 큽니다.
> 위 후보는 **v1.3.0 이후**에 하나씩 넣는 것을 권장합니다.

## 제외

| 항목 | 이유 |
|---|---|
| WinGet/AppX 설치·제거 자동화 | 공급망·지원 부담, 우리 앱 범위 밖 |
| UAC 수준 변경, Windows Update 끄기 | 보안 위험 |
| 서비스·드라이버 일괄 비활성화 | 부팅 실패·앱 오작동 |
| Autounattend/ISO 제작 | 별도 제품 영역 |
| 테마·작업 표시줄 커스터마이즈 | 게임 최적화와 거리, 유지보수 부담 |
| `Undo All` 일괄 되돌리기 | 항목별 되돌리기·복원 지점으로 충분 |
| 코드/XML/이미지 복사 | GPL·PolyForm 라이선스 위반 위험 |

## 참고 링크

- Winhance: <https://github.com/memstechtips/Winhance> — PolyForm Shield 1.0.0
- optimizerDuck: <https://github.com/itsfatduck/optimizerDuck> — GPL-3.0
- WinUtil: <https://github.com/ChrisTitusTech/winutil> — MIT
- BleachBit: <https://github.com/bleachbit/bleachbit> — GPL-3.0
- 확인일: 2026-12-11
