Unicode True
RequestExecutionLevel user
ManifestDPIAware true
ManifestSupportedOS all
!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "x64.nsh"
!include "WinVer.nsh"
!include "Sections.nsh"
!include "FileFunc.nsh"
!define APP "Codex 배치 복원"
!define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\CodexLayoutWidget"
!define RUNKEY "Software\Microsoft\Windows\CurrentVersion\Run"
Name "${APP}"
OutFile "dist\CodexLayout-Setup.exe"
InstallDir "$LOCALAPPDATA\Programs\CodexLayoutWidget"
SetCompressor /SOLID lzma
BrandingText "Codex Layout Widget     1.0.0"
VIProductVersion 1.0.0.0
VIAddVersionKey "ProductName" "${APP}"
VIAddVersionKey "FileDescription" "${APP} 설치"
VIAddVersionKey "FileVersion" "1.0.0"
VIAddVersionKey "LegalCopyright" "Codex Layout Widget"
!define MUI_ICON "bin\CodexLayout.ico"
!define MUI_UNICON "bin\CodexLayout.ico"
!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TITLE "Codex 배치 복원 설치"
!define MUI_WELCOMEPAGE_TEXT "현재 Windows 계정에 위젯을 설치합니다.$\r$\n$\r$\n최대 3대의 모니터와 가상 데스크톱 3개에서 Codex 창을 원하는 위치로 복원할 수 있습니다.$\r$\n$\r$\nWindows 11 x64 (24H2 이상 권장) 및 Microsoft Store 버전 Codex 앱 로그인이 필요합니다. 처음에는 위젯에서 사용할 창을 직접 선택하세요.$\r$\n$\r$\n이미 설치했다면 위젯을 닫고 진행하세요. 저장한 배치는 유지됩니다."
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_RUN "$INSTDIR\CodexLayout.exe"
!define MUI_FINISHPAGE_RUN_TEXT "위젯 열기"
!define MUI_FINISHPAGE_SHOWREADME "$INSTDIR\사용법.txt"
!define MUI_FINISHPAGE_SHOWREADME_TEXT "사용법 보기"
!define MUI_FINISHPAGE_SHOWREADME_NOTCHECKED
!define MUI_FINISHPAGE_TEXT "시작 메뉴에 위젯과 바로 복원 버튼을 추가했습니다.$\r$\n$\r$\n작업표시줄에 고정하려면 위젯을 열고 작업표시줄 아이콘을 오른쪽 클릭한 뒤 ‘작업 표시줄에 고정’을 선택하세요."
!insertmacro MUI_PAGE_FINISH
!define MUI_UNCONFIRMPAGE_TEXT_TOP "위젯과 이 PC에 저장된 위젯 설정 및 복원 기록을 삭제합니다. Codex 앱과 실제 채팅은 그대로 유지됩니다. 위젯을 닫고 진행하세요."
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Korean"

!macro StopTools
 System::Call 'kernel32::OpenMutexW(i 0x100000,i 0,w "Local\LayoutWidgetLauncher") p.r0'
 ${If} $0 != 0
  System::Call 'kernel32::CloseHandle(p r0)'
  MessageBox MB_ICONEXCLAMATION|MB_OK "열려 있는 배치 위젯을 닫고 다시 실행하세요." /SD IDOK
  Abort
 ${EndIf}
 System::Call 'kernel32::OpenMutexW(i 0x100000,i 0,w "Local\LayoutWidgetDirect") p.r0'
 ${If} $0 != 0
  System::Call 'kernel32::CloseHandle(p r0)'
  MessageBox MB_ICONEXCLAMATION|MB_OK "배치 복원이 끝난 후 다시 실행하세요." /SD IDOK
  Abort
 ${EndIf}
 System::Call 'kernel32::OpenEventW(i 2,i 0,w "Local\LayoutWidgetSessionTrackerStop") p.r0'
 ${If} $0 != 0
  System::Call 'kernel32::SetEvent(p r0)'
  System::Call 'kernel32::CloseHandle(p r0)'
  StrCpy $1 100
  ${Do}
   Sleep 100
   System::Call 'kernel32::OpenMutexW(i 0x100000,i 0,w "Local\LayoutWidgetSessionTracker") p.r0'
   ${If} $0 == 0
    ${ExitDo}
   ${EndIf}
   System::Call 'kernel32::CloseHandle(p r0)'
   IntOp $1 $1 - 1
   ${If} $1 == 0
    MessageBox MB_ICONEXCLAMATION|MB_OK "기록을 저장하고 있습니다. 잠시 후 다시 실행하세요." /SD IDOK
    Abort
   ${EndIf}
  ${Loop}
  Sleep 300
 ${EndIf}
!macroend

Section "배치 위젯 및 시작 메뉴 바로가기" Core
 SectionIn RO
 SetShellVarContext current
 !insertmacro StopTools
 SetOutPath "$INSTDIR"
 File "bin\CodexLayout.exe"
 File "bin\CodexLayout.ico"
 File "bin\VirtualDesktopAccessor.dll"
 File "bin\VirtualDesktopAccessor-LICENSE.txt"
 File "bin\SessionAccess.dll"
 File "bin\SessionTracker.exe"
 File "bin\Restore-SavedLayout.ps1"
 File "bin\사용법.txt"
 SetOverwrite off
 File "bin\saved-layout.json"
 SetOverwrite on
 WriteUninstaller "$INSTDIR\Uninstall.exe"
 CreateDirectory "$SMPROGRAMS\Codex Layout Widget"
 CreateShortCut "$SMPROGRAMS\Codex Layout Widget\${APP}.lnk" "$INSTDIR\CodexLayout.exe"
 CreateShortCut "$SMPROGRAMS\Codex Layout Widget\저장한 배치 바로 복원.lnk" "$INSTDIR\CodexLayout.exe" "--restore"
 CreateShortCut "$SMPROGRAMS\Codex Layout Widget\배치 위젯 사용법.lnk" "$INSTDIR\사용법.txt"
 WriteRegStr HKCU "${KEY}" "DisplayName" "${APP}"
 WriteRegStr HKCU "${KEY}" "DisplayVersion" "1.0.0"
 WriteRegStr HKCU "${KEY}" "InstallLocation" "$INSTDIR"
 WriteRegStr HKCU "${KEY}" "DisplayIcon" "$INSTDIR\CodexLayout.exe"
 WriteRegStr HKCU "${KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
 WriteRegStr HKCU "${KEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
 WriteRegDWORD HKCU "${KEY}" "NoModify" 1
 WriteRegDWORD HKCU "${KEY}" "NoRepair" 1
 DeleteRegValue HKCU "${RUNKEY}" "CodexLayoutWidget"
 ${If} ${FileExists} "$DESKTOP\Codex 배치 위젯.lnk"
  ReadRegDWORD $1 HKCU "${KEY}" "DesktopLink"
  ${If} $1 == 1
   Delete "$DESKTOP\Codex 배치 위젯.lnk"
  ${EndIf}
 ${EndIf}
 DeleteRegValue HKCU "${KEY}" "DesktopLink"
SectionEnd
Section "바탕 화면에 위젯 바로가기 만들기" Desk
 ${IfNot} ${FileExists} "$DESKTOP\Codex 배치 위젯.lnk"
  CreateShortCut "$DESKTOP\Codex 배치 위젯.lnk" "$INSTDIR\CodexLayout.exe"
  WriteRegDWORD HKCU "${KEY}" "DesktopLink" 1
 ${EndIf}
SectionEnd
Section /o "Windows 로그인 시 저장한 배치 자동 복원" Logon
 WriteRegStr HKCU "${RUNKEY}" "CodexLayoutWidget" '"$INSTDIR\CodexLayout.exe" --logon'
SectionEnd

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
 !insertmacro MUI_DESCRIPTION_TEXT ${Core} "현재 사용자 전용입니다. 시작 메뉴에서 위젯과 바로 복원을 사용할 수 있습니다."
 !insertmacro MUI_DESCRIPTION_TEXT ${Desk} "바탕 화면에 배치를 편집하는 위젯 바로가기를 추가합니다."
 !insertmacro MUI_DESCRIPTION_TEXT ${Logon} "로그인할 때 저장된 창을 자동으로 엽니다. 처음에 위젯에서 각 창을 지정하세요."
!insertmacro MUI_FUNCTION_DESCRIPTION_END

Function .onInit
 ${IfNot} ${IsNativeAMD64}
 ${OrIfNot} ${AtLeastWin11}
  MessageBox MB_ICONSTOP|MB_OK "Windows 11 x64가 필요합니다." /SD IDOK
  Abort
 ${EndIf}
 SetShellVarContext current
 ReadRegStr $0 HKCU "${KEY}" "InstallLocation"
 ${If} $0 != ""
  ${IfNot} ${FileExists} "$DESKTOP\Codex 배치 위젯.lnk"
   !insertmacro UnselectSection ${Desk}
  ${EndIf}
 ${EndIf}
 ReadRegStr $0 HKCU "${RUNKEY}" "CodexLayoutWidget"
 ${If} $0 != ""
  !insertmacro SelectSection ${Logon}
 ${EndIf}
 ${GetParameters} $0
 ClearErrors
 ${GetOptions} $0 "/AUTORESTORE=" $1
 ${IfNot} ${Errors}
  ${If} $1 == "1"
   !insertmacro SelectSection ${Logon}
  ${ElseIf} $1 == "0"
   !insertmacro UnselectSection ${Logon}
  ${EndIf}
 ${EndIf}
FunctionEnd

Section "Uninstall"
 SetShellVarContext current
 !insertmacro StopTools
 DeleteRegValue HKCU "${RUNKEY}" "CodexLayoutWidget"
 ReadRegDWORD $1 HKCU "${KEY}" "DesktopLink"
 ${If} $1 == 1
  Delete "$DESKTOP\Codex 배치 위젯.lnk"
 ${EndIf}
 Delete "$SMPROGRAMS\Codex Layout Widget\${APP}.lnk"
 Delete "$SMPROGRAMS\Codex Layout Widget\저장한 배치 바로 복원.lnk"
 Delete "$SMPROGRAMS\Codex Layout Widget\배치 위젯 사용법.lnk"
 RMDir "$SMPROGRAMS\Codex Layout Widget"
 Delete "$INSTDIR\CodexLayout.exe"
 Delete "$INSTDIR\CodexLayout.ico"
 Delete "$INSTDIR\VirtualDesktopAccessor.dll"
 Delete "$INSTDIR\VirtualDesktopAccessor-LICENSE.txt"
 Delete "$INSTDIR\SessionAccess.dll"
 Delete "$INSTDIR\SessionTracker.exe"
 Delete "$INSTDIR\Restore-SavedLayout.ps1"
 Delete "$INSTDIR\사용법.txt"
 Delete "$INSTDIR\saved-layout.json"
 Delete "$INSTDIR\saved-layout.json.previous"
 Delete "$INSTDIR\monitor-map.json"
 Delete "$INSTDIR\monitor-map.json.previous"
 Delete "$INSTDIR\last-sessions.json"
 Delete "$INSTDIR\last-sessions.json.previous"
 Delete "$INSTDIR\last-sessions.json.tmp"
 Delete "$INSTDIR\last-sessions.json.restore.tmp"
 Delete "$INSTDIR\saved-layout.json.tmp"
 Delete "$INSTDIR\split-window-bindings.json"
 Delete "$INSTDIR\launcher-last-result.txt"
 Delete "$INSTDIR\saved-last-result.json"
 Delete "$INSTDIR\saved-layout.log"
 Delete "$INSTDIR\saved-layout.log.previous"
 Delete "$INSTDIR\session-tracker-error.txt"
 Delete "$INSTDIR\widget-position.txt"
 Delete "$INSTDIR\last-before.json"
 Delete "$INSTDIR\Uninstall.exe"
 RMDir "$INSTDIR"
 DeleteRegKey HKCU "${KEY}"
SectionEnd

