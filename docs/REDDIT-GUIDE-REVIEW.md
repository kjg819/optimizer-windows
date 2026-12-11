# Reddit 최적화 가이드 2건 검토 (2026-12-11)

사용자가 공유한 Reddit 글 2건을 읽고 **우리 앱에 참고할 가치가 있는지** 평가한 메모입니다.
결론부터: **둘 다 기능 추가 근거로는 부적합**하고, 1번은 특히 참고하지 않는 게 좋습니다.

## 결론 요약

| 글 | 평가 | 이유 |
|---|---|---|
| **r/UltimateMove — "2026 UltimateMove Guide"** | ❌ 참고하지 않음 | 유료 최적화 서비스 홍보 글. 과장된 수치, 위험한 tweak, 댓글에서도 "AI Slop" 지적 |
| **r/Argaming — "Mi Guía Definitiva v2"** | ⚠️ 부분 참고 | 실무자 글이라 1번보다 낫지만, 좋은 원칙과 위험한 tweak이 섞여 있음. 그대로 따르면 안 됨 |

두 글 모두 **우리 앱의 새 기능 후보**를 제공하지는 않습니다.
이미 우리 앱에 있거나, 정책상 넣지 않는 항목이 대부분입니다.

---

## 1. r/UltimateMove — "How to Optimize Windows 11 for Gaming Performance in 2026"

- 작성자: KaRzyeCS2 (UltimateMove)
- 게시: 2026-01-23
- 성격: **유료 원격 최적화·코칭 서비스 홍보 글**. 본문에 서비스 가격($60~250)과 상담 링크가 포함됨.
- 반응: 게시 직후 기준 **2점**, 댓글에서 "AI Slop"이라는 지적도 나옴.

### 상단 5개 주장

| 주장 | 평가 |
|---|---|
| VBS/Memory Integrity 끄기 → 5~10% FPS | **보안 위험.** 우리 앱은 `sec.memory.integrity`에서 꺼져 있으면 **켜라고 경고**함. 일부 안티치트는 메모리 무결성을 요구 |
| Game Mode + HAGS 켜기 → 3~8% | 효과는 게임·하드웨어별로 다름. 우리 앱에 이미 **Game Mode·HAGS 항목과 검사**가 있음 |
| 고성능 전원 계획 → 최대 20% | **과장.** 데스크톱에서 체감은 제한적이고, AMD X3D·노트북에서는 균형(Balanced)이 더 나을 수 있음 |
| GPU 드라이버 업데이트 → 5~15% | 맞는 방향. 다만 "Clean Install" 강제는 상황에 따라 불필요 |
| 시작프로그램 정리 → 1~4GB RAM | **과장.** 항목별 사용량 차이가 큼. 우리 앱은 항목별 영향도를 표시 |

### 위험하거나 근거가 약한 항목

- **VBS/Memory Integrity 끄기** — 보안 기능을 끄는 것을 "Low risk"라고 표현. 우리 앱 정책과 정면 충돌
- **Intelligent Standby List Cleaner(ISLC)** — 대기 메모리 비우기. 우리 앱이 명시적으로 제외한 RAM 클리너 계열
- **Process Lasso / 게임 우선순위 High** — 게임·안티치트 충돌 가능. 우리 앱은 우선순위 변경을 넣지 않음
- **BIOS C-State 끄기, 가상화 끄기** — 발열·전력·VM/WSL·보안에 영향. 일반 사용자에게 권할 항목이 아님
- **DNS를 1.1.1.1로 변경 → 핑 감소** — DNS는 **게임 핑에 거의 영향 없음**. 이름 조회만 빨라짐
- **Defender 예외에 Documents·AppData 추가** — 보안을 크게 약화. 게임 폴더 예외도 최소한으로
- **DirectX/C++ "All-in-One" 재설치** — 출처 불명 번들보다 Microsoft 공식 런타임 사용
- **텔레메트리 끄기 → 디스크 10~20% 절약** — 과장. 원격 분석의 디스크 사용량은 작음

> 이 글의 댓글에는 오히려 **"평균 FPS보다 1% low·프레임타임·온도가 중요하다", "VBS·전원·레지스트리 일괄 tweak은 하드웨어·게임별 차이가 크다", "변경 전후를 측정하라"**는 합리적인 조언이 있습니다.
> 본문보다 댓글이 더 정확한 경우입니다.

---

## 2. r/Argaming — "Mi Guía Definitiva de optimización para Windows 11 v2"

- 작성자: GecKoTDF
- 게시: 2025-04-23
- 반응: **398점, 댓글 144개**. 시스템 엔지니어 18년 경력이라고 밝힘.
- 1번보다 훨씬 구체적이고, **좋은 원칙과 위험한 tweak이 섞여 있음**.

### 참고할 만한 좋은 원칙

- Windows를 깨끗하게 설치하고 **Windows Update → 선택적 업데이트 → GPU·칩셋 드라이버**를 공식 사이트에서 설치
- 데스크톱은 고성능, **노트북은 균형** 전원 계획
- **프레임 상한을 모니터 주사율보다 약간 낮게** (예: 144Hz → 141) 설정해 프레임타임 안정화
- **변경 전후를 측정**하고, 게임별로 테스트
- 온도·스로틀링 확인, XMP/EXPO, 2 vs 4 램 슬롯, NIC/MSI tweak은 효과가 작다는 판단
- BIOS는 확실할 때만, 실패 시 CMOS 초기화 방법을 숙지

### 그대로 따르면 안 되는 항목

| 항목 | 이유 |
|---|---|
| **Massgrave 정품 인증 우회** | 불법·보안 위험. 우리 앱과 무관 |
| **WinUtil Standard + OO ShutUp10 일괄 적용** | 초보자가 한 번에 많은 변경을 하면 원인 추적이 어려움. 우리 앱은 항목별 적용·되돌리기 |
| **AppX 패키지 일괄 제거** | Store·Teams·OneDrive·Xbox 등 앱 손상. 우리 앱은 개별 tweak만 |
| **Defender를 Panda Free로 교체** | 보안 제품 교체는 사용자 선택이지 최적화가 아님. Defender 예외·설정은 정책상 건드리지 않음 |
| **HPET/BCD 타이머 tweak (`useplatformtick`, `disabledynamictick`)** | 근거가 약하고 시스템 타이머·절전에 영향. 댓글에서도 "placebo" 지적 |
| **ISLC(대기 메모리 청소)** | 우리 앱이 제외한 RAM 클리너. 작성자는 "ISLC polling rate = 마우스 polling rate"라고 설명했지만, 댓글에서 **RAM 검사 주기**라고 정정됨 |
| **Game Mode 끄기** | 게임·하드웨어별 차이. 일괄로 끄는 근거 없음 |
| **셰이더 캐시 10GB / Threaded Optimization Off** | 효과가 입증되지 않음. 게임·드라이버별 차이 |
| **1600 DPI 최소, 4000~8000Hz 폴링 강권** | 일반 사용자에게 과한 일반화. 감도·모니터·게임별 차이 |
| **모든 시작프로그램 끄기** | 드라이버·오디오·RGB·보안 앱까지 꺼질 수 있음. 우리 앱은 항목별 판단 |

> 댓글에서도 **ISLC polling rate 오류**, **HPET placebo**, **AMD X3D는 Balanced 권장** 같은 지적이 나옵니다.
> 398점이라는 인기와 별개로, **검증된 출처라기보다 개인 경험담**으로 봐야 합니다.

---

## 우리 앱과 비교

| 항목 | 우리 앱 |
|---|---|
| VBS/HVCI | `sec.memory.integrity` — 꺼져 있으면 **켜라고 경고** |
| Game Mode | `reg.gamemode` tweak + `perf.gamemode` 검사 |
| HAGS | `reg.hags` tweak + `gpu.hags` 검사 |
| 고성능 전원 | `power.highperf` (Low, 표준 프리셋 포함) |
| 시작프로그램 | 항목별 영향도·사용/사용 안 함 |
| Nagle | `net.nagle` (Medium, 표준 프리셋 제외) |
| 텔레메트리 | `svc.diagtrack` + 예약 작업 |
| 정리 | 임시 파일·캐시·휴지통·TRIM |
| RAM 클리너 | **없음 (정책상 제외)** |
| 프로세스 우선순위 | **없음 (정책상 제외)** |
| VBS 끄기 | **없음 (보안 검사는 유지)** |
| Defender 조작 | **없음 (정책상 제외)** |

## 우리 앱에 반영할 만한 것

**새 기능은 사실상 없습니다.** 굳이 꼽으면:

1. **`power.highperf` 설명 보강 검토**
   - 현재 Low 위험·표준 프리셋 포함
   - AMD X3D(듀얼 CCD)나 노트북에서는 **균형(Balanced)이 더 나을 수 있음**
   - "노트북·X3D에서는 균형을 먼저 시험하세요" 정도의 설명/조건 추가 검토
   - 위험 등급 변경·프리셋 제외는 **사용자 승인 없이 하지 않음**
2. **"왜 이 기능이 없나요?" FAQ**
   - VBS 끄기, RAM 클리너, 프로세스 우선순위, Defender 조작을 넣지 않는 이유를 설명
   - 가이드 글을 따라 하다가 문제가 생기는 사용자를 줄이는 데 도움
3. **1% low·프레임타임 중심의 설명**
   - 평균 FPS보다 1% low·프레임타임·온도가 중요하다는 관점은 우리 앱의 검사/설명에 이미 일부 반영

## 결론

- **1번 글은 광고성·과장·위험한 tweak**이 많아 참고하지 않습니다.
- **2번 글은 좋은 원칙이 있지만**, 불법 인증 우회·보안 제품 교체·HPET/ISLC·AppX 일괄 삭제 같은 항목이 섞여 있어 **그대로 따르면 안 됩니다**.
- 두 글 모두 **"기능을 더 넣자"는 근거가 아니라, "왜 우리 앱은 VBS 끄기·RAM 클리너·프로세스 우선순위를 넣지 않는가"를 설명하는 자료**로 쓰는 게 맞습니다.

## 출처

- r/UltimateMove: <https://www.reddit.com/r/UltimateMove/comments/1qkv5b3/how_to_optimize_windows_11_for_gaming_performance/>
- r/Argaming: <https://www.reddit.com/r/Argaming/comments/1k69bqw/mi_gu%C3%ADa_definitiva_de_optimizaci%C3%B3n_para_windows/>
- Reddit 직접 접근이 차단되어 PullPush/Arctic Shift 아카이브로 본문·댓글을 확인했습니다.
- 확인일: 2026-12-11
