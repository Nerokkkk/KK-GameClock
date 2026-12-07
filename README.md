# GameClock

게임 화면 위에 현실 시간을 `2026.12.06(일) 21:18` 형식으로 띄우는 오버레이 (C# .NET 8 WPF).

## 사용법
1. `dist\GameClock.exe` 실행 → 트레이 아이콘이 생깁니다 (더블클릭 또는 우클릭 → 설정 열기).
2. 설정창 `+ 게임 추가`에서 실행 중인 프로그램을 고르거나 `.exe`를 직접 선택합니다.
3. 글꼴·크기·색·뒷배경·외곽선·투명도·위치를 바꾸면 **즉시 미리보기와 저장**이 됩니다. 미리보기 시계를 마우스로 끌어도 됩니다.
4. 등록한 게임이 **맨 앞 창일 때만** 시계가 보입니다. 등록하지 않은 프로그램에서는 숨겨집니다.
5. `Ctrl+Alt+T`: 시계 숨기기/보이기. 설정창에서 부팅 시 자동 실행도 켤 수 있습니다.

## 예약 종료
설정창 `종료 예약` 탭에서 설정하고 **`예약 저장`** 을 눌러야 적용됩니다.

| 모드 | 동작 |
|------|------|
| 매일 반복 | 선택한 요일의 지정 시각마다 종료 |
| 한 번만 | 다음 해당 시각에 1회 종료 후 예약 꺼짐 |
| N시간 N분 후 | 저장한 시점부터 계산해 1회 종료 후 예약 꺼짐 |

| 남은 시간 | 동작 |
|-----------|------|
| N분(5~60, 기본 10) | 알림창 + 효과음 |
| 5분 | 시계 굵게 + 1초마다 배경색 순환(빨·주·노·초·파·검·흰) |
| 2분 | 알림창, 시계가 초 카운트다운으로 전환 |
| 60·30·10초 | 알림창 + 효과음 |
| 0초 | Windows 종료 |

- 5분 전부터는 맨 앞 창과 무관하게(시계 숨김 상태여도) 표시합니다. 게임이 아닌 화면에서는 게임 목록의 `기본(게임 외 화면)` 설정을 씁니다.
- `Ctrl+Alt+S` 미루기(기본 10분), `Ctrl+Alt+C` 이번 종료 취소. 예약이 있을 때만 등록되며 트레이 메뉴에서도 할 수 있습니다.
- 강제 종료(`/f`)는 기본 OFF입니다. 켜면 저장하지 않은 작업이 사라질 수 있습니다.
- **드라이런**을 켜면 PC를 끄지 않고 `error.log`에 `종료 실행됨(드라이런)`만 기록합니다. `지금 테스트(시뮬레이션)` 버튼은 항상 드라이런입니다.
- 목표 시각이 지난 뒤 앱을 켜거나, 절전 복귀 등으로 직전 30초 동안 경고를 보여주지 못했다면 종료하지 않고 다음 예약으로 넘어갑니다(once/timer는 꺼집니다).
- 시뮬레이션은 실제 종료를 하지 않으며, 실제 예약의 사전 알림 구간까지는 미룰 수 없습니다.
- 앱이 꺼져 있으면 종료되지 않습니다. 부팅 시 자동 실행을 권장합니다.
- 미루기·취소 상태는 저장하지 않습니다. 매일 반복에서 취소한 뒤 목표 시각 전에 앱을 다시 켜면 그 회차가 다시 잡힙니다.

설정 파일: `%APPDATA%\GameClock\config.json` (직접 편집해도 되지만 설정창을 권장), 오류 로그: 같은 폴더의 `error.log`.

## 반드시 알아둘 점
- 게임을 **창모드 또는 테두리 없는 창모드(Borderless)** 로 실행해야 보입니다. 전체화면 전용(Exclusive) 모드에서는 가려집니다.
- 게임을 **관리자 권한**으로 실행하면 시계가 그 위로 올라오지 못할 수 있습니다 (이 경우 GameClock도 관리자 권한으로 실행).
- 안티치트로 보호된 게임은 exe 경로 조회가 막혀 감지되지 않을 수 있습니다.
- Microsoft Store/Game Pass(UWP) 게임은 감지되지 않습니다.
- 전체화면 전용 모드에서는 종료 알림창도 가려지므로 효과음이 유일한 신호입니다. Windows 기본 소리는 시스템 볼륨을 따르고, 설정의 볼륨은 WAV/MP3 파일에 적용됩니다(0이면 전체 음소거).
- 위치는 "모서리 + 여백(픽셀)" 기준이라 해상도가 바뀌어도 모서리를 기준으로 유지됩니다.

## 빌드 (개발자)
.NET 8 SDK 필요: `winget install Microsoft.DotNet.SDK.8`

```
build.bat      # 테스트 실행 후 dist\GameClock.exe (단일 exe, .NET 런타임 포함 약 63MB) 생성
dotnet test GameClock.Tests
```

개발 중 실기동은 환경 변수 `GAMECLOCK_DATA_DIR`에 임시 폴더를 지정합니다. 실사용 설정·로그·자동실행을 건드리지 않고, 종료는 항상 드라이런입니다.

## 구조
```
GameClock/
  Core/       순수 로직 (AnchorMath, TimeFormatter, ProfileNormalizer, ShutdownSchedule, ColorCycle ...) — 테스트 대상
  Models/     AppConfig, GameProfile
  Services/   ConfigService, ForegroundWatcher, ClockController, TrayIconService, AutostartService, HotkeyService, ShutdownScheduler, ShutdownCoordinator ...
  Views/      OverlayWindow, AlertWindow, SettingsWindow, ShutdownTab, ProcessPickerWindow
GameClock.Tests/
```
