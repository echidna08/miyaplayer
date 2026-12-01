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
