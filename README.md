# GameClock

게임 화면 위에 현실 시간을 `2026.12.06(일) 21:18` 형식으로 띄우는 오버레이 (C# .NET 8 WPF).

## 사용법
1. `dist\GameClock.exe` 실행 → 트레이 아이콘이 생깁니다 (더블클릭 또는 우클릭 → 설정 열기).
2. 설정창 `+ 게임 추가`에서 실행 중인 프로그램을 고르거나 `.exe`를 직접 선택합니다.
3. 글꼴·크기·색·뒷배경·외곽선·투명도·위치를 바꾸면 **즉시 미리보기와 저장**이 됩니다. 미리보기 시계를 마우스로 끌어도 됩니다.
4. 등록한 게임이 **맨 앞 창일 때만** 시계가 보입니다. 등록하지 않은 프로그램에서는 숨겨집니다.
5. `Ctrl+Alt+T`: 시계 숨기기/보이기. 설정창에서 부팅 시 자동 실행도 켤 수 있습니다.

설정 파일: `%APPDATA%\GameClock\config.json` (직접 편집해도 되지만 설정창을 권장), 오류 로그: 같은 폴더의 `error.log`.

## 반드시 알아둘 점
- 게임을 **창모드 또는 테두리 없는 창모드(Borderless)** 로 실행해야 보입니다. 전체화면 전용(Exclusive) 모드에서는 가려집니다.
- 게임을 **관리자 권한**으로 실행하면 시계가 그 위로 올라오지 못할 수 있습니다 (이 경우 GameClock도 관리자 권한으로 실행).
- 안티치트로 보호된 게임은 exe 경로 조회가 막혀 감지되지 않을 수 있습니다.
- Microsoft Store/Game Pass(UWP) 게임은 감지되지 않습니다.
- 위치는 "모서리 + 여백(픽셀)" 기준이라 해상도가 바뀌어도 모서리를 기준으로 유지됩니다.

## 빌드 (개발자)
.NET 8 SDK 필요: `winget install Microsoft.DotNet.SDK.8`

```
build.bat      # 테스트 실행 후 dist\GameClock.exe (단일 exe, .NET 런타임 포함 약 63MB) 생성
dotnet test GameClock.Tests
```

## 구조
```
GameClock/
  Core/       순수 로직 (AnchorMath, TimeFormatter, ProfileNormalizer) — 테스트 대상
  Models/     AppConfig, GameProfile
  Services/   ConfigService, ForegroundWatcher, ClockController, TrayIconService, AutostartService, HotkeyService ...
  Views/      OverlayWindow, SettingsWindow, ProcessPickerWindow
GameClock.Tests/
```
