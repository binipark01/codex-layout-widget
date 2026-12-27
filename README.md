# Codex 배치 복원

Windows 11 x64에서 가상 데스크톱과 모니터별로 Codex 창을 배치하고 마지막 채팅을 다시 여는 독립 제작 위젯입니다.

**[설치 파일 다운로드](https://github.com/binipark01/codex-layout-widget/releases/latest/download/CodexLayout-Setup.exe)** · [릴리스 목록](https://github.com/binipark01/codex-layout-widget/releases) · [사용법](src/사용법.txt)

## 설치 및 사용

1. Microsoft Store 버전의 Codex 앱에 로그인합니다. Windows 11 x64 환경을 사용하세요.
2. 릴리스에서 `CodexLayout-Setup.exe`를 실행하고 로그인 시 자동 복원 여부를 선택합니다. 설치 파일에는 코드 서명이 없습니다.
3. 시작 메뉴에서 **Codex 배치 복원**을 열고 데스크톱과 모니터가 만나는 칸을 눌러 Codex(C), ChatGPT(G) 또는 빈칸을 선택합니다. ChatGPT는 Codex 앱 안의 모드입니다.
4. 가로 화면은 반반, 세로 화면은 한 창으로 시작합니다. 각 칸의 메뉴에서 바꿀 수 있습니다.
5. **↻** 또는 시작 메뉴의 **저장한 배치 바로 복원**을 누릅니다. 위젯을 작업 표시줄에 고정하려면 실행 중인 아이콘을 오른쪽 클릭해 고정하세요.

최대 4개 모니터와 가상 데스크톱 3개를 지원합니다. 창 맞춤이 켜져 있어야 반반 배치가 작동합니다. Windows 빌드와 한국어·영어 Codex 앱의 메뉴 구성에 따라 동작이 달라질 수 있습니다.

## 네 번째 모니터

기존 세 화면의 장치 정보를 확인할 수 있으면 번호와 저장된 채팅을 유지하고 추가 화면에 4번을 지정합니다. 처음부터 네 대를 연결해 설치한 경우에는 주 화면의 위쪽 경계선을 지나는 모니터부터 왼쪽 순으로 번호를 붙입니다. 왼쪽·가운데·오른쪽 화면과 가운데 위쪽 화면을 사용하면 위쪽이 4번입니다.

4번 열에서도 데스크톱마다 전체 창 한 개 또는 반반 창 두 개를 선택할 수 있습니다. 새 칸은 비어 있습니다.

## 저장 데이터

초기 배치는 비어 있습니다. 백그라운드 추적기가 선택된 창의 채팅 제목과 프로젝트명을 현재 사용자 폴더 `%LOCALAPPDATA%\Programs\CodexLayoutWidget`에 기록합니다. 채팅 본문과 프로젝트 파일을 다른 PC로 옮기지 않습니다. 앱에서 찾을 수 없거나 제목만으로 구분하기 어려운 채팅은 복원을 건너뛸 수 있습니다.

재설치하면 저장된 배치를 유지합니다. Windows 설정의 설치된 앱에서 제거하면 위젯의 설정과 복원 기록도 삭제됩니다.

## 소스에서 빌드

Windows 11 x64, Windows PowerShell 5.1, .NET Framework 4.x의 64비트 C# 컴파일러와 [NSIS 3.13](https://sourceforge.net/projects/nsis/files/NSIS%203/3.13/)을 사용합니다. NSIS 압축을 풀어 `tools\nsis-3.13\makensis.exe`가 존재하도록 두거나 실행 파일이 있는 폴더를 PATH에 추가합니다. 저장소 루트에서 실행하세요.

```powershell
powershell.exe -NoProfile -File .\Build.ps1
powershell.exe -NoProfile -File .\TestMonitors.ps1
```

설치 파일은 `dist\CodexLayout-Setup.exe`에 생성됩니다. 테스트는 모의 모니터 구성을 검사합니다.

가상 데스크톱 제어에는 [VirtualDesktopAccessor](https://github.com/Ciantic/VirtualDesktopAccessor/releases/tag/2024-12-16-windows11)를 사용합니다. [동봉 라이선스](src/VirtualDesktopAccessor-LICENSE.txt)를 확인하세요.
