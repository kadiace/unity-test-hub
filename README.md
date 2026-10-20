# Unity Test Hub

내부 LAN 플레이테스트용 파일 기반 빌드 배포 및 Unity 로그 조회 MVP입니다. 세 하위 디렉터리는 각각 독립 Git 서브모듈이며, 데이터베이스·Docker·계정 시스템은 사용하지 않습니다.

| 구성 요소 | 기본 주소 | 역할 |
| --- | --- | --- |
| `unity-collector` | `http://0.0.0.0:8080` | LAN 로그 배치 수신, localhost 관리 API, 로컬 파일 보관 |
| `unity-dashboard` | `http://localhost:5000` | 로컬 빌드·세션·로그 조회 |
| `unity-telemetry-sdk` | Unity UPM 패키지 | Unity 로그 자동 수집, JSONL 기록, 배치 업로드 |

각 서브모듈의 `README.md`에서 설치, 설정, 실행 명령 및 제한을 확인하세요. Collector를 먼저 실행한 다음 Dashboard를 시작하고, Unity 프로젝트에 SDK를 설치해 프로젝트 ID와 개발/릴리스 Collector URL을 설정합니다. 방화벽에서는 TCP 8080을 **신뢰하는 내부 /24 네트워크에만** 허용하며, 5000은 localhost 전용입니다. Windows 관리자 PowerShell에서 예를 들면 `New-NetFirewallRule -DisplayName 'Unity Test Hub Collector' -Direction Inbound -Action Allow -Protocol TCP -LocalPort 8080 -RemoteAddress 192.168.1.0/24`를 실행하고 실제 네트워크의 CIDR 및 Collector 설정값을 일치시킵니다. HTTP 평문과 자체 인증이 없는 클라이언트 메타데이터를 사용하므로 공용망에 노출하지 마세요. 외부망에서는 HTTPS와 인증이 필요합니다.

루트에서 `dotnet run --project integration/Integration.csproj`를 실행하면 격리된 임시 저장소와 임의의 loopback 포트에서 Collector를 기동한 다음 SDK gzip 업로드, HTTP 201 확인, 세션 조회와 구조화 이벤트 원본 보존을 확인합니다. .NET 10 SDK가 필요합니다.

## 공통 로그 계약

`POST /api/v1/logs/batches`에 `application/x-ndjson` 본문을 전송합니다. gzip을 사용할 때만 `Content-Encoding: gzip`을 추가합니다. `X-Project-Id`, `X-Build-Id`, `X-Session-Id`, `X-Batch-Id` 헤더가 필수입니다. 각 줄은 독립 JSON 객체이며 `schema_version: 1`, UTC `timestamp_utc`, `project_id`, `version`, `build_id`, `client_id`, `session_id`, 세션 내 단조 증가 `seq`, `kind` (`log|event|metric`), `level`, `category`, `scene`, `message`를 포함합니다. `event_name`, `stack_trace`, `data_json`은 선택 항목이며 `data_json`은 JSON 값을 담은 문자열입니다. 동일 배치 ID와 동일 본문은 재전송 성공으로 처리하며, 내용이 다르면 충돌입니다. 서버가 성공을 반환해야 SDK의 진행 위치를 확정합니다.

서브모듈의 라이선스와 별개로 외부 LogKit의 코드는 가져오지 않습니다. 로컬 버퍼·증분 전송·재시도라는 설계 아이디어만 참고했습니다.
