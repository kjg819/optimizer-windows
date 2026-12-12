# Optimizer v2.0.0 최종 점검 결과

> 점검일: 2026-12-12 · 대상: v2.0.0 (릴리스 완료)

## 후보

| 항목 | 값 |
|---|---|
| 파일 | `artifacts/Optimizer-v2.0.0.exe` |
| 크기 | 67,611,083 bytes (64.5 MB) |
| SHA256 | `A5BEDC67808DDEAE2851140A2FF6BBF296DBF219AFA802817C35443DFBC5DBC6` |
| ProductVersion | `2.0.0+4c303f6701fb5a30f1a8c04c8c9993ee42c33795` |
| 빌드 커밋 | `4c303f6` |

## 빌드·테스트

| 항목 | 결과 |
|---|---|
| `dotnet build -warnaserror` | 경고 0 · 오류 0 |
| 단위 테스트 | **362개 통과** (Core 305 · App 57) |
| 의존성 감사 | `dotnet list package --vulnerable` 취약 패키지 **0** |
| 문서 개수 일치 | README ↔ 카탈로그 테스트 통과 |

## VM 검증 (Windows 11 26H2, build 26300)

| 항목 | 결과 |
|---|---|
| GUI 시작 | 프로세스 정상, UI 예외 없음 |
| WPF 렌더 스모크 (`--render-preview`) | exit 0, PNG 84,177 bytes |
| 대화상자 렌더 (settings·cleanup-files·cleanup-failures·confirm) | exit 0, PNG 생성 |
| 확장 자가 점검 (power·Nagle·service) | **10단계: 9 PASS · 1 SKIP**, 저널 0→0 |
| E2E UI 자동화 | `%TEMP%` 마커 실제 삭제 PASS · 시작프로그램 끄기 PASS |
| `--self-test` | **9 / 9 PASS**, 저널 0 → 0 변경 |

## ReadyToRun 제외

- R2R 적용 후보는 VM에서 메인 창 생성 시 `System.BadImageFormatException (0x8007000B)`이 발생했습니다.
- `MediaContextNotificationWindow` 생성 단계에서 실패해 WPF 창이 열리지 않았습니다.
- 자가 점검은 헤드리스라 이 문제를 잡지 못했습니다.
- 배포 크기 유지·안정성을 위해 R2R을 제외하고, CI에 WPF 렌더 스모크를 추가했습니다.
- 최종 후보는 R2R 없이 단일 파일 압축·한국어 위성 리소스·BinaryFormatter 비활성만 적용했습니다.
- 부분 R2R(`PublishReadyToRunExcludeReferences`)도 검토했지만 산출물이 사실상 동일해 채택하지 않았습니다.

## CI

- Build · Test · Publish · WPF render smoke · Self-test 단계 구성
- 태그 push 시 `csproj <Version>` ↔ 태그 ↔ `ProductVersion` 대조
- 최종 코드 커밋(`d228874`) 기준 CI 통과 확인

## 비고

- v2.0.0 태그·GitHub 릴리스 완료: https://github.com/kjg819/optimizer-windows/releases/tag/v2.0.0
- 코드 서명은 정책상 보류입니다. 배포 시 SHA256을 함께 안내합니다.
