# 세리니가 마가주께!

혼자 쓰려고 만들었다가 세린이가 귀여워서 배포해요. 저도 직접 써 보면서 테스트 중인 베타 버전이에요.

요일과 시간을 정해 게임, 앱, 웹사이트 사용을 제한하는 Windows용 집중 모드예요.

[Windows x64 다운로드](https://github.com/BadaBori/serini-focus-mode/releases/tag/v0.2.3)

![잠금 요일과 상태, 랜덤 일러스트가 보이는 메인 화면](screenshots/main.png)

## 상황별 화면

### 차단할 앱과 시간 정하기

요일과 시작·종료 시간, 차단할 실행 파일, 해제할 때 기다릴 시간을 직접 정할 수 있어요.

저장한 차단 항목을 삭제하거나 해제 대기 시간을 바꿀 때는 현재 설정된 시간으로 5단계 확인을 거쳐요.

![예시 앱을 등록한 잠금 일정과 대기 시간 옵션](screenshots/options.png)

### 웹사이트 차단하기

**옵션 → 차단할 웹사이트**에서 도메인을 추가해요. 앱과 사이트는 기본 일정을 따르고, 각 항목의 **상세 설정**에서 별도 일정을 지정할 수 있어요.

기본 설정에서는 확장 설치 없이 현재 보고 있는 탭을 확인해요. 잠금이 시작되거나 탭·주소가 바뀔 때 등록한 도메인과 일치하면 해당 탭을 닫아요. 백그라운드 탭은 선택할 때 확인해요. [브라우저 확장 연결 방법](https://github.com/BadaBori/serini-focus-mode/blob/v0.2.3/src/BrowserExtension/README.md)

### 잠금을 풀고 싶을 때

설정한 대기 시간을 5단계에 걸쳐 기다려요. 해제 절차를 시작할 때 고른 프리셋에 따라 세린의 그림과 대사가 이어져요.

| 1단계 | 2단계 |
| --- | --- |
| ![10초부터 시작하는 잠금 해제 1단계](screenshots/unlock-step-1.png) | ![다음 일러스트와 대사가 나오는 잠금 해제 2단계](screenshots/unlock-step-2.png) |

### 앱을 막았을 때와 잠금을 유지했을 때

잠금 중에 등록한 앱을 막으면 알림을 띄워요. 해제 도중 **잠금 유지**를 누르면 세린이 잘했다고 토닥여 줘요.

| 앱 차단 알림 | 잠금 유지 알림 |
| --- | --- |
| ![세린의 앱 차단 알림](screenshots/app-blocked.png) | ![세린의 잠금 유지 칭찬 알림](screenshots/lock-kept.png) |

## 시작하기

1. Windows x64용 ZIP을 내려받아 원하는 폴더에 압축을 풀어요.
2. `FocusMode.exe`를 실행해요. 종료 감시 프로그램인 `FocusMode.Watchdog.exe`는 같은 폴더에 둬요.
3. **옵션**에서 막을 실행 파일이나 웹사이트 주소를 등록하고 잠금 요일·시간을 저장해요.

런타임은 ZIP에 포함돼 있어요. 앱은 잠금 시간에 등록된 프로그램을 종료할 수 있으니, 차단 목록에 추가하기 전에 열려 있는 작업을 저장해 주세요.

## 자동 시작과 제거

- **옵션 → Windows 로그인 시 자동 시작**에서 로그인할 때 실행할지 정할 수 있어요. 창을 닫으면 트레이에서 계속 실행돼요.
- 관리자 권한으로 실행한 대상은 Windows가 종료를 거부할 수 있어요. 이 경우 트레이에서 **관리자 권한으로 다시 시작**을 선택할 수 있어요.
- 제거하려면 먼저 자동 시작을 끄고 저장한 뒤 트레이에서 **종료**를 선택해요. 앱이 종료되면 압축을 풀었던 폴더를 지워요. 사용자별 설정은 `%LOCALAPPDATA%\FocusMode`에 저장돼요.

## 소스에서 빌드하기

`src`에는 WPF 앱 본체와 화면 리소스가 있고, `guard`에는 종료 감시 프로그램이 있어요. 버전별 소스 ZIP도 릴리스에서 받을 수 있어요. [v0.2.3 소스 ZIP](https://github.com/BadaBori/serini-focus-mode/releases/download/v0.2.3/SeriniFocus-v0.2.3-source.zip)

Windows에 .NET 10 SDK를 설치한 뒤, 저장소 루트에서 두 프로젝트를 같은 `out` 폴더로 빌드하세요. [Microsoft .NET 10 SDK 다운로드](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)

```powershell
dotnet build .\src\FocusMode.csproj -c Release -o .\out
dotnet build .\guard\FocusMode.Watchdog.csproj -c Release -o .\out
```

`out\FocusMode.exe`를 실행하세요. 소스에서 빌드한 파일은 .NET 10 Desktop Runtime을 사용해요.
