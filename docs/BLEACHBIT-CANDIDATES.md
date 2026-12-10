# BleachBit 참고 정리 후보 (2026-12-11)

[BleachBit](https://www.bleachbit.org/)은 Windows/Linux를 지원하는 **GPLv3 오픈소스** 정리 도구입니다.
앱별 캐시·로그 삭제, 미리보기, 파일 완전 삭제(Shred), 여유 공간 덮어쓰기를 제공합니다.

> **라이선스 주의**: BleachBit은 GPLv3입니다. 코드·XML 정의를 우리 MIT 프로젝트에 복사하지 않습니다.
> 이 문서는 **기능과 경로를 참고만** 하고, 구현은 독자적으로 작성합니다.

현재 우리 앱: 정리 32개 · 트윅 63개 · 검사 57개 · Windows 설정 18개.
BleachBit는 100여 개 cleaner가 있지만 대부분 Linux·레거시 앱이라 Windows 게임 PC와 무관합니다.

## 이미 겹치는 항목

| BleachBit | 우리 앱 |
|---|---|
| 임시 파일 | `temp.user`, `temp.windows` |
| 브라우저 캐시 | `chrome.cache`, `edge.cache`, `firefox.cache`, `browser.other` |
| Discord 캐시 | `discord.cache` |
| Teams·Slack·Zoom 캐시 | `chat.cache` |
| Steam 캐시 | `steam.appcache`, `steam.shadercache` |
| 썸네일 캐시 | `thumbcache` |
| Windows 업데이트 캐시 | `wu.download` |
| 오류 보고 | `wer.reports` |
| 휴지통 | `recycle.bin` |
| DirectX·GPU 셰이더 캐시 | `shader.d3d`, `shader.nvidia`, `shader.amd` |

우리 앱은 여기에 **위험 등급 · 기본값 · 건너뛴 파일 사유 · 저널/복원 지점**을 더한 상태입니다.

## 추가 후보 (낮은 위험 · 캐시/로그만)

| 후보 | 경로 | 위험 | 비고 |
|---|---|---|---|
| VS Code 계열 캐시 | `%APPDATA%\Code\Cache`, `CachedData`, `GPUCache`, `logs` | 낮음 | Code/Cursor/VSCodium/Insiders 변형. 실행 중이면 건너뜀 |
| Office 진단 로그 | `%LOCALAPPDATA%\Microsoft\Office\OffDiag` | 낮음 | 최근 문서·설정은 건드리지 않음 |
| Java 배포 캐시 | `%APPDATA%\Sun\Java\Deployment\cache`<br>`%LOCALAPPDATA%\Sun\Java\Deployment\cache` | 낮음 | Java 설치 시에만 존재 |
| VLC 아트·크래시 | `%APPDATA%\vlc\art`, `%APPDATA%\vlc\crashdump` | 낮음 | 재생 기록은 제외 |
| TeamViewer 로그 | `%APPDATA%\TeamViewer\TeamViewer*_Logfile.log` | 낮음 | 연결 기록(MRU)·`Connections.txt`는 제외 |
| Windows Media Player 캐시 | `%LOCALAPPDATA%\Microsoft\Media Player\Cache*`, `Transcoded Files Cache`, `Grafikcache\LocalMLS` | 낮음 | 사용 빈도 낮음. 와일드카드 지원 필요 |
| Adobe Acrobat 캐시 | `%LOCALAPPDATA%\Adobe\Acrobat\*\Cache` | 낮음 | 버전 폴더 와일드카드 지원 필요 |
| WinRAR 임시 파일 | `%ProgramFiles%\WinRAR\*.tmp` | 낮음 | 권한 필요, 실효 작음 |

### 우선순위

1. **VS Code 계열** — 개발자·방송 환경에서 용량이 큼
2. **Office 진단 로그** — 안전하고 확실함
3. **Java 배포 캐시** — 오래된 PC에서 수백 MB 가능
4. **VLC 아트·크래시** — 작지만 안전
5. **TeamViewer 로그** — 원격 지원 PC에서 누적
6. WMP·Adobe·WinRAR — resolver 확장 또는 실효 대비 비용이 커서 후순위

## 넣지 않는 항목

| 항목 | 이유 |
|---|---|
| Shred(파일 완전 삭제) | 복구 불가. 게임 최적화와 무관하고 실수 위험이 큼. 우리 앱은 휴지통 경유 |
| 여유 공간 덮어쓰기 | SSD 마모·수십 분~수 시간 소요, 체감 효과 제한 |
| 방문 기록·쿠키·비밀번호 | 사용자 데이터 삭제. 우리 앱은 캐시만 |
| 최근 문서·Explorer MRU·Shellbags | 편의 데이터 삭제, 레지스트리 조작. 이득 낮음 |
| Defender 검사 기록·격리·정의 백업 | 보안 기록 삭제 금지 |
| Skype 채팅 DB | 대화 기록 삭제 |
| TeamViewer MRU·`Connections.txt` | 접속 기록 삭제 |
| 메모리·스왑 비우기 | 효과 제한, 시스템 부하 |
| 레지스트리 클리너 | 기존 정책상 금지. BleachBit에도 일반 레지 클리너는 없음 |

## v1.3.0 반영 제안

- 새 그룹 **`앱 캐시`** 로 VS Code · Office 진단 · Java · VLC · TeamViewer 5종 추가
  - 모두 **낮음** 위험, 기본 ON
  - 실행 중인 앱의 파일은 기존 엔진처럼 건너뛰고 사유 표시
- WMP·Adobe는 resolver의 디렉터리 와일드카드 지원 후 추가 (기본 OFF)
- 기존 **휴지통 기본 OFF + 경고**, **DNS/Store 캐시 도구**와 함께 `정밀 정리`로 묶음
- 정리 목록이 32 → 37개로 늘어나므로 **그룹 접기/검색**을 함께 검토

## 참고

- BleachBit `master`의 `cleaners/*.xml`을 2026-12-11에 확인했습니다.
- 경로는 Windows 설치 환경에 따라 없을 수 있으며, 우리 앱은 없는 경로를 자동으로 건너뜁니다.
