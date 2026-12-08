# MiyaPlayer

광고 없는 가벼운 Windows 동영상 플레이어입니다. 재생은 [mpv](https://mpv.io/)가 맡고, 창·메뉴·설정 화면은 C# / WPF로 직접 만들었습니다.

**[⬇ 최신 버전 받기 (Releases)](https://github.com/echidna08/miyaplayer/releases/latest)**

![MiyaPlayer 재생 화면](docs/miyaplayer-2.png)

## 필요한 것

| 항목 | 내용 |
|---|---|
| 운영체제 | Windows 10 / 11 |
| 런타임 | [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) |
| 재생 엔진 | `mpv.exe` — 아래 순서로 찾습니다 |
| 미리보기 썸네일 (선택) | `ffmpeg.exe` — 없으면 탐색 막대 미리보기만 꺼집니다 |

`mpv.exe`를 찾는 순서
1. 프로그램 폴더의 `mpv\mpv.exe` 또는 `mpv.exe`
2. `C:\Program Files\MPV Player\`, `C:\Program Files\mpv\`
3. `%LOCALAPPDATA%\Programs\mpv\`
4. `PATH`

## 기능

- mpv를 `--wid`로 WPF 창 안에 붙이고, named pipe JSON IPC로 재생과 속성을 제어
- 익숙한 기본 단축키. 메뉴와 환경 설정의 단축키 표가 같은 목록 하나에서 만들어짐
- 오디오 이퀄라이저 · 음량 평준화 · 피치, 영상 반전 · 선명하게 · 노이즈 제거 · 360° 보기
- A-B 구간 반복, 화면 캡처, 자막 탐색기
- 한 번만 실행 — 이미 켜진 창으로 파일을 넘겨 받음, Windows '연결 프로그램' 등록
- SMI 자막은 CP949로 읽고, UTF-8 자막은 자동 감지

![MiyaPlayer 환경 설정](docs/miyaplayer-1.png)

## 직접 빌드

```
dotnet build -c Release
```

배포용(ReadyToRun):

```
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishReadyToRun=true -o dist
```

## 폴더 구성

| 폴더 | 내용 |
|---|---|
| `Engine/` | mpv 프로세스 실행과 JSON IPC 통신 |
| `Core/` | 재생 상태, 단축키·동작 목록, 설정 저장, ffmpeg 도구 |
| `Interop/` | Win32 호출, 영상 호스트 창, 메모리 정리 |
| `Controls/` | 탐색 막대 |
| `Windows/` | 환경 설정 · 제어판 · 정보 · 자막 탐색기 창 |


---

## 개발 노트

| 항목 | 내용 |
|---|---|
| 기간 | 2026.11 |
| 인원 | 1인 개발 |
| 역할 | 기획 · 설계 · 디자인 · 성능 측정 (코드 작성은 Claude Code) |
| 기술 | Claude Code, C#, WPF, .NET 10, mpv, Win32 Interop, ReadyToRun |

**만든 방식**
코드는 Claude Code(AI 에이전트)가 작성했고, 저는 아래 판단과 검증을 맡았습니다.

- 구조: 재생 엔진 mpv를 WPF 창에 붙이고 named pipe JSON IPC로 제어하는 방식을 정했습니다.
- 측정: 메모리(225MB → 101MB)와 창 크기 조절 시간(약 13ms → 5ms)을 같은 PC · 같은 날 기준으로 전후 측정했습니다.
- 디버깅: 특정 녹화 영상만 멈추는 문제를 H.264 Baseline 영상과 디코더 조합으로 좁혀, 그 파일만 디코더를 바꾸게 했습니다.

**해결한 문제**

- **문제:** 창 크기를 조절할 때 한 단계에 약 13ms씩 걸려 버벅임
  **해결:** 직접 그린 제목 표시줄과 GPU 렌더링 대신 기본 제목 표시줄 + 소프트웨어 렌더링으로 바꿔 약 5ms로 단축 (같은 날 같은 PC 기준 측정)
- **문제:** oCam으로 녹화한 영상이 NVIDIA 그래픽에서 같은 화면만 반복되며 멈춘 것처럼 보임
  **해결:** 원인을 H.264 Baseline(프레임당 slice 약 35개) 영상과 d3d11va 디코더 조합으로 좁힘. 평소엔 메모리가 적은 d3d11va를 쓰고, Lua 스크립트가 Baseline 영상을 감지하면 그 파일만 NVDEC으로 전환

자세한 내용: [포트폴리오](https://echidna08.github.io/#/projects/miyaplayer)
