# 정리 정의 파일 (cleanup.json)

파일 정리 화면의 32개 대상은 exe에 포함된 **기본 정의**와, 사용자가 덮어쓸 수 있는
`%LOCALAPPDATA%\Optimizer\definitions\cleanup.json`으로 구성됩니다.
브라우저·앱 캐시 경로가 바뀌어도 앱을 새로 빌드하지 않고 JSON만 수정할 수 있습니다.

## 적용 순서

1. `cleanup.json`이 없으면 **exe에 포함된 기본 정의**를 사용합니다.
2. 파일이 있으면 **JSON Schema 검증 + 의미 검증**을 통과해야 사용합니다.
3. 검증에 실패하면 기본 정의로 되돌리고, 파일 정리 화면 상단에 경고를 표시합니다.
   (자세한 원인은 `%LOCALAPPDATA%\Optimizer\logs`에 기록)
4. 파일을 수정한 뒤에는 **앱을 다시 시작**해야 반영됩니다.

화면의 `정의 v2026.12.1 · 기본` 표시가 현재 사용 중인 정의 버전과 출처입니다.
`정의 파일 열기`를 누르면 기본 정의를 복사해 편집용 파일을 만들고 탐색기에서 선택합니다.

## 안전 규칙

- 정의 파일은 **데이터만** 담습니다. 스크립트·명령·코드를 실행하지 않습니다.
- `..` 경로, 와일드카드(`*`, `?`) 경로, 드라이브 루트 자체는 거부합니다.
- 삭제 직전에는 기존 `PathGuard`가 보호 폴더·루트 포함 관계를 다시 검사합니다.
- 알 수 없는 `resolver`는 해당 항목만 건너뜁니다.
- 원격 URL에서 정의를 내려받는 기능은 없습니다. (읽기 전용 데이터라도 공급망 위험 때문에 보류)

## 구조

```json
{
  "version": "2026.12.1",
  "targets": [
    {
      "id": "chrome.cache",
      "name": "Chrome 캐시",
      "description": "Chrome 프로필의 캐시·코드 캐시·GPU 캐시를 삭제합니다.",
      "kind": "directory",
      "risk": "low",
      "requiresAdmin": false,
      "defaultEnabled": true,
      "resolver": "paths",
      "profileRoots": [
        { "path": "%LOCALAPPDATA%\\Google\\Chrome\\User Data", "rootIsProfile": false }
      ],
      "caches": ["Cache", "Code Cache", "GPUCache"]
    }
  ]
}
```

| 필드 | 필수 | 설명 |
|---|---|---|
| `id` | ✅ | 고유 ID. `a-z0-9._-` 2~64자 |
| `name`, `description` | ✅ | 화면에 표시할 이름·설명 |
| `kind` | ✅ | `directory` 또는 `recycle` |
| `risk` | ✅ | `low` · `medium` · `high` |
| `resolver` | ✅ | 아래 표 참고 |
| `paths` | 조건부 | `%ENV%` 변수를 포함할 수 있는 경로 템플릿 |
| `profileRoots` | 선택 | 프로필을 스캔할 루트. `rootIsProfile=true`면 루트 자체가 프로필(Opera) |
| `caches` | 조건부 | 각 프로필에서 삭제할 하위 폴더 이름 |
| `pattern` | 선택 | 파일 패턴 (기본 `*`) |
| `recursive` | 선택 | 하위 폴더 재귀 여부 (기본 `true`) |
| `exclude` | 선택 | 스캔에서 제외할 폴더 이름 |
| `requiresAdmin` | 선택 | 관리자 권한 필요 여부 |
| `defaultEnabled` | 선택 | 기본 선택 여부 (기본 `true`) |
| `category` | 선택 | `temp` · `cache` · `recycle` (없으면 ID로 추론) |
| `effectNote` | 선택 | 카드에 표시할 주의 문구 |

### resolver

| 값 | 동작 |
|---|---|
| `paths` | `paths`의 고정 경로 + `profileRoots`의 프로필 캐시를 함께 수집 |
| `webview2` | `paths[0]`(기본 `%LOCALAPPDATA%`) 아래 `EBWebView\프로필\caches`만 수집 |
| `steam-appcache` | Steam 설치 루트 아래 `paths` 하위 경로(`appcache`, `htmlcache`) |
| `steam-shadercache` | Steam 루트 + 각 드라이브의 SteamLibrary 아래 `paths` |
| `nvidia-downloader` | `paths` 루트의 하위 폴더 중 `exclude`를 뺀 폴더 |
| `recycle` | 경로 없이 휴지통 비우기 (Shell API) |

## 검증

- 기본 정의는 단위 테스트에서 스키마·32개 ID·환경 변수 확장을 확인합니다.
- 사용자 정의가 깨져도 앱은 기본 정의로 정상 동작합니다.
- JSON Schema: `src/Optimizer.Core/Cleanup/Definitions/cleanup.schema.json`

## 라이선스

JSON Schema 검증에 **JsonSchema.Net**(MIT)과 그 의존성(Humanizer.Core, Json.More.Net, JsonPointer.Net, 모두 MIT)을 사용합니다.
자세한 내용은 `THIRD-PARTY-NOTICES.md`를 참고하세요.
