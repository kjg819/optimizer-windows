# Optimizer v1.4.0

> 릴리스: 2026-12-11

파일 정리에 **앱 캐시 5종**을 추가하고, 시스템 검사의 **페이지 파일 표시**를 개선했습니다. 새로운 위험 트윅은 추가하지 않았습니다.

## 파일 정리 — 32 → 37개

앱이 쌓아 두는 캐시·로그만 골라 정리합니다. 모두 **낮음 위험·기본 선택 ON**이며, 실행 중인 파일은 기존 엔진이 건너뛰고 사유를 표시합니다.

| 항목 | 대상 |
|---|---|
| VS Code 계열 캐시 | Code · Code Insiders · Cursor · VSCodium의 `Cache` · `CachedData` · `GPUCache` · `logs` |
| Office 진단 로그 | `%LOCALAPPDATA%\Microsoft\Office\OffDiag` (최근 문서·설정 제외) |
| Java 배포 캐시 | Sun Java `Deployment\cache` (다음 실행 때 다시 받음) |
| VLC 아트·크래시 | `art` · `crashdump` (재생 기록은 유지) |
| TeamViewer 로그 | `TeamViewer*_Logfile*.log`만 삭제. 연결 기록(`Connections.txt`)·설정은 제외 |

정의 버전은 `2026.12.2`입니다.

## 시스템 검사 — 페이지 파일 표시

- 페이지 파일을 `C: 시스템 관리` / `C: 사용자 지정 4,096–8,192 MB` / `없음`으로 표시합니다.
- **꺼져 있거나**, 사용자 지정 최대 크기 합이 **1GB 미만**일 때만 `권장`으로 안내합니다.
- 고정 크기로 바꾸는 트윅은 추가하지 않았습니다. 시스템 관리 크기를 권장합니다.

## 검증

- 단위 테스트 **154개** 통과
- VM `OptimizerTest` (Windows 11 Home 26H2, build 26300.9457)
  - `--self-test` **9 / 9 PASS**, exit 0, 저널 변화 0건
  - 파일 정리 화면 1024×480에서 **37개 대상**, `정의 v2026.12.2 · 기본` 표시
  - 앱 캐시 5종 카드 렌더링·스캔 확인
  - TeamViewer: 로그 1 KB만 집계, `Connections.txt` 5 MB 제외 확인
- 페이지 파일 표시는 VM(페이지 파일 없음 → `권장`)과 호스트(사용자 지정 32,768–65,536 MB → `정상`)에서 확인

## 파일

- 릴리스 자산: `Optimizer-v1.4.0.exe` (단일 실행 파일, 72,855,643 bytes / 69.5 MB)
- SHA256: `01DBD7F4A62A109C61C21CDDA24746F8FB220D454C4951368EE2FD763F6ED065`
- 빌드 기준 커밋: `8e5ad7b`

## 업데이트 방법

자동 업데이트는 사용하지 않습니다.

1. 설정 → 정보 → `최신 릴리스` 또는 GitHub Releases에서 `Optimizer-v1.4.0.exe`를 내려받습니다.
2. 실행 중인 Optimizer를 종료합니다.
3. 기존 exe를 새 파일로 교체합니다.
4. 다시 실행합니다.

설정·저널은 `%LOCALAPPDATA%\Optimizer`에 있어 exe 교체 후에도 유지됩니다.

## 알려진 제한

- 코드 서명을 하지 않아 SmartScreen·백신 경고가 표시될 수 있습니다. SHA256을 확인하세요.
- 자동 업데이트·레지스트리 클리너·RAM 부스트·Defender 조작은 제공하지 않습니다.
