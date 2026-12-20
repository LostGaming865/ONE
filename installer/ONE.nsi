; ONE installer (NSIS 3, Modern UI 2).
; Build: cd installer && makensis -DVERSION=1.7.2 ONE.nsi   ->   publish/ONE-Setup.exe
; Installs per user (no admin) into %LOCALAPPDATA%\Programs\ONE. If the .NET 8 Desktop
; Runtime or the WebView2 Runtime is missing, it downloads Microsoft's installer and runs it.

Unicode true
!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "FileFunc.nsh"

!ifndef VERSION
  !define VERSION "1.0.0"
!endif
!define APP "ONE"
!define PUBLISHER "ONE"
!define EXE "ONE.exe"
!define UNINST_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\ONE"
!define DOTNET_URL "https://aka.ms/dotnet/8.0/windowsdesktop-runtime-win-x64.exe"
!define WEBVIEW2_URL "https://go.microsoft.com/fwlink/p/?LinkId=2124703"
!define WEBVIEW2_GUID "{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}"

Name "${APP}"
OutFile "..\publish\ONE-Setup.exe"
InstallDir "$LOCALAPPDATA\Programs\ONE"
InstallDirRegKey HKCU "Software\ONE" "InstallDir"
RequestExecutionLevel user
SetCompressor /SOLID lzma
BrandingText "ONE ${VERSION}"

VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "ONE"
VIAddVersionKey "FileDescription" "ONE Setup"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "LegalCopyright" "ONE"

!define MUI_ICON "one.ico"
!define MUI_UNICON "one.ico"
!define MUI_WELCOMEFINISHPAGE_BITMAP "welcome.bmp"
!define MUI_UNWELCOMEFINISHPAGE_BITMAP "welcome.bmp"
!define MUI_HEADERIMAGE
!define MUI_HEADERIMAGE_RIGHT
!define MUI_HEADERIMAGE_BITMAP "header.bmp"
!define MUI_HEADERIMAGE_UNBITMAP "header.bmp"
!define MUI_ABORTWARNING

; Filled in .onInit: a fresh install or an update of the version already installed.
Var IsUpdate
Var OldVersion
Var WasRunning
Var WelcomeTitle
Var WelcomeText

!define MUI_WELCOMEPAGE_TITLE "$WelcomeTitle"
!define MUI_WELCOMEPAGE_TEXT "$WelcomeText"
!define MUI_FINISHPAGE_RUN "$INSTDIR\${EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "Start ONE"

!insertmacro MUI_PAGE_WELCOME
; An update keeps the folder and the shortcuts of the installed version: no need to ask again.
!define MUI_PAGE_CUSTOMFUNCTION_PRE SkipOnUpdate
!insertmacro MUI_PAGE_COMPONENTS
!define MUI_PAGE_CUSTOMFUNCTION_PRE SkipOnUpdate
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES

!insertmacro MUI_LANGUAGE "English"

; ---------------------------------------------------------------- helpers

; ${StrContains} $out "needle" "haystack": $out = needle when found, else "".
Var STR_HAYSTACK
Var STR_NEEDLE
Var STR_CONTAINS_VAR_1
Var STR_CONTAINS_VAR_2
Var STR_CONTAINS_VAR_3
Var STR_CONTAINS_VAR_4
Var STR_RETURN_VAR
!macro StrContainsFunction PREFIX
Function ${PREFIX}StrContains
  Exch $STR_NEEDLE
  Exch 1
  Exch $STR_HAYSTACK
  StrCpy $STR_RETURN_VAR ""
  StrCpy $STR_CONTAINS_VAR_1 -1
  StrLen $STR_CONTAINS_VAR_2 $STR_NEEDLE
  StrLen $STR_CONTAINS_VAR_4 $STR_HAYSTACK
  loop:
    IntOp $STR_CONTAINS_VAR_1 $STR_CONTAINS_VAR_1 + 1
    StrCpy $STR_CONTAINS_VAR_3 $STR_HAYSTACK $STR_CONTAINS_VAR_2 $STR_CONTAINS_VAR_1
    StrCmp $STR_CONTAINS_VAR_3 $STR_NEEDLE found
    StrCmp $STR_CONTAINS_VAR_1 $STR_CONTAINS_VAR_4 done
    Goto loop
  found:
    StrCpy $STR_RETURN_VAR $STR_NEEDLE
  done:
  Pop $STR_NEEDLE
  Exch $STR_RETURN_VAR
FunctionEnd
!macroend
!insertmacro StrContainsFunction ""
!insertmacro StrContainsFunction "un."
!macro _StrContainsConstructor OUT NEEDLE HAYSTACK
  Push `${HAYSTACK}`
  Push `${NEEDLE}`
  Call StrContains
  Pop `${OUT}`
!macroend
!define StrContains '!insertmacro "_StrContainsConstructor"'
!macro _UnStrContainsConstructor OUT NEEDLE HAYSTACK
  Push `${HAYSTACK}`
  Push `${NEEDLE}`
  Call un.StrContains
  Pop `${OUT}`
!macroend
!define UnStrContains '!insertmacro "_UnStrContainsConstructor"'


; Downloads $1 (url) to $2 (file) with Windows' own curl, falling back to PowerShell.
Function Download
  DetailPrint "Downloading $1"
  nsExec::ExecToLog '"$SYSDIR\curl.exe" -L --fail --silent --show-error -o "$2" "$1"'
  Pop $0
  ${If} $0 != 0
    nsExec::ExecToLog 'powershell -NoProfile -ExecutionPolicy Bypass -Command "[Net.ServicePointManager]::SecurityProtocol=[Net.SecurityProtocolType]::Tls12; Invoke-WebRequest -UseBasicParsing -Uri ''$1'' -OutFile ''$2''"'
    Pop $0
  ${EndIf}
FunctionEnd

; $0 = 1 when the .NET 8 Desktop Runtime (x64) is installed.
Function HasDotnet8Desktop
  StrCpy $0 0
  FindFirst $1 $2 "$PROGRAMFILES64\dotnet\shared\Microsoft.WindowsDesktop.App\8.*"
  ${If} $2 != ""
    StrCpy $0 1
  ${EndIf}
  FindClose $1
FunctionEnd

; $0 = 1 when the Edge WebView2 Runtime is installed (machine-wide or for this user).
Function HasWebView2
  StrCpy $0 0
  SetRegView 64
  ReadRegStr $1 HKLM "SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\${WEBVIEW2_GUID}" "pv"
  ${If} $1 == ""
    ReadRegStr $1 HKLM "SOFTWARE\Microsoft\EdgeUpdate\Clients\${WEBVIEW2_GUID}" "pv"
  ${EndIf}
  ${If} $1 == ""
    ReadRegStr $1 HKCU "Software\Microsoft\EdgeUpdate\Clients\${WEBVIEW2_GUID}" "pv"
  ${EndIf}
  SetRegView 32
  ${If} $1 != ""
  ${AndIf} $1 != "0.0.0.0"
    StrCpy $0 1
  ${EndIf}
FunctionEnd

; ---------------------------------------------------------------- sections

Section "ONE (required)" SecMain
  SectionIn RO

  ; A running ONE locks its exe: close it, the new version replaces it.
  DetailPrint "Closing ONE if it is running …"
  nsExec::Exec 'taskkill /IM ${EXE} /F'
  Pop $0
  ${If} $0 == 0
    Sleep 1000
  ${EndIf}
  ${If} $IsUpdate == 1
    DetailPrint "Updating ONE $OldVersion to ${VERSION} in $INSTDIR"
  ${EndIf}
  SetOverwrite on

  SetOutPath "$INSTDIR"
  File "..\publish\${EXE}"
  File "one.ico"

  ; .NET 8 Desktop Runtime
  Call HasDotnet8Desktop
  ${If} $0 == 0
    DetailPrint "The .NET 8 Desktop Runtime is missing."
    StrCpy $1 "${DOTNET_URL}"
    StrCpy $2 "$TEMP\windowsdesktop-runtime-8-x64.exe"
    Call Download
    ${If} ${FileExists} "$2"
      DetailPrint "Installing the .NET 8 Desktop Runtime (Windows asks for permission) …"
      ExecWait '"$2" /install /quiet /norestart' $0
      Delete "$2"
    ${EndIf}
    Call HasDotnet8Desktop
    ${If} $0 == 0
      MessageBox MB_ICONEXCLAMATION|MB_OK "ONE needs the .NET 8 Desktop Runtime (x64), which could not be installed automatically.$\r$\n$\r$\nThe download page opens now. Install it, then start ONE." /SD IDOK
      ExecShell "open" "https://dotnet.microsoft.com/download/dotnet/8.0"
    ${EndIf}
  ${EndIf}

  ; WebView2 Runtime (ONE's window)
  Call HasWebView2
  ${If} $0 == 0
    DetailPrint "The WebView2 Runtime is missing."
    StrCpy $1 "${WEBVIEW2_URL}"
    StrCpy $2 "$TEMP\MicrosoftEdgeWebview2Setup.exe"
    Call Download
    ${If} ${FileExists} "$2"
      DetailPrint "Installing the WebView2 Runtime …"
      ExecWait '"$2" /silent /install' $0
      Delete "$2"
    ${EndIf}
  ${EndIf}

  ; Start menu
  CreateShortcut "$SMPROGRAMS\ONE.lnk" "$INSTDIR\${EXE}" "" "$INSTDIR\${EXE}" 0

  ; Uninstaller + entry in "Apps & features"
  WriteUninstaller "$INSTDIR\Uninstall ONE.exe"
  WriteRegStr HKCU "Software\ONE" "InstallDir" "$INSTDIR"
  WriteRegStr HKCU "${UNINST_KEY}" "DisplayName" "ONE"
  WriteRegStr HKCU "${UNINST_KEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINST_KEY}" "Publisher" "${PUBLISHER}"
  WriteRegStr HKCU "${UNINST_KEY}" "DisplayIcon" "$INSTDIR\${EXE}"
  WriteRegStr HKCU "${UNINST_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINST_KEY}" "UninstallString" '"$INSTDIR\Uninstall ONE.exe"'
  WriteRegStr HKCU "${UNINST_KEY}" "QuietUninstallString" '"$INSTDIR\Uninstall ONE.exe" /S'
  WriteRegDWORD HKCU "${UNINST_KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINST_KEY}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  IntFmt $0 "0x%08X" $0
  WriteRegDWORD HKCU "${UNINST_KEY}" "EstimatedSize" "$0"

  ; A silent update (/S) starts ONE again if it was running before.
  ; "/SHOW" comes from ONE's own "Update now": start ONE with its window, whatever ran before.
  ${GetParameters} $R0
  ClearErrors
  ${GetOptions} $R0 "/SHOW" $R1
  ${IfNot} ${Errors}
    Exec '"$INSTDIR\${EXE}" --updated'
  ${ElseIf} ${Silent}
  ${AndIf} $WasRunning == 1
    Exec '"$INSTDIR\${EXE}" --minimized'
  ${EndIf}
SectionEnd

Section "Desktop shortcut" SecDesktop
  CreateShortcut "$DESKTOP\ONE.lnk" "$INSTDIR\${EXE}" "" "$INSTDIR\${EXE}" 0
SectionEnd

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SecMain} "ONE itself, a Start menu entry and the uninstaller."
  !insertmacro MUI_DESCRIPTION_TEXT ${SecDesktop} "A shortcut to ONE on your desktop."
!insertmacro MUI_FUNCTION_DESCRIPTION_END

; ---------------------------------------------------------------- install or update

Function .onInit
  StrCpy $IsUpdate 0
  ReadRegStr $OldVersion HKCU "${UNINST_KEY}" "DisplayVersion"
  ReadRegStr $0 HKCU "Software\ONE" "InstallDir"
  ${If} $0 != ""
  ${AndIf} ${FileExists} "$0\${EXE}"
    StrCpy $IsUpdate 1
    StrCpy $INSTDIR $0
    ; Keep the user's choice about the desktop shortcut.
    ${IfNot} ${FileExists} "$DESKTOP\ONE.lnk"
      SectionSetFlags ${SecDesktop} 0
    ${EndIf}
  ${EndIf}

  ; Is ONE running right now?
  StrCpy $WasRunning 0
  nsExec::ExecToStack 'tasklist /FI "IMAGENAME eq ${EXE}" /NH'
  Pop $0
  Pop $1
  ${StrContains} $2 "${EXE}" $1
  ${If} $2 != ""
    StrCpy $WasRunning 1
  ${EndIf}

  ${If} $IsUpdate == 1
    StrCpy $WelcomeTitle "Update ONE to ${VERSION}"
    ${If} $OldVersion == ""
      StrCpy $OldVersion "an older version"
    ${EndIf}
    StrCpy $WelcomeText "ONE $OldVersion is installed in:$\r$\n$INSTDIR$\r$\n$\r$\nSetup replaces it with ONE ${VERSION}. Your sims, profiles and settings stay as they are.$\r$\n$\r$\nIf ONE is running, Setup closes it first.$\r$\n$\r$\nClick Next to update."
  ${Else}
    StrCpy $WelcomeTitle "Welcome to ONE ${VERSION}"
    StrCpy $WelcomeText "ONE starts your sim racing apps together with your sim and closes them again when you quit.$\r$\n$\r$\nSetup installs ONE for your Windows user. If the .NET 8 Desktop Runtime or the WebView2 Runtime is missing, Setup downloads it from Microsoft.$\r$\n$\r$\nClick Next to continue."
  ${EndIf}
FunctionEnd

Function SkipOnUpdate
  ${If} $IsUpdate == 1
    Abort
  ${EndIf}
FunctionEnd

; ---------------------------------------------------------------- uninstaller

Section "Uninstall"
  nsExec::Exec 'taskkill /IM ${EXE} /F'
  Pop $0
  Sleep 800

  Delete "$INSTDIR\${EXE}"
  Delete "$INSTDIR\one.ico"
  Delete "$INSTDIR\Uninstall ONE.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\ONE.lnk"
  Delete "$DESKTOP\ONE.lnk"

  ; Windows tasks ONE made for apps with "As admin" on (\ONE\Start …, \ONE\Stop …). Only an
  ; admin may delete them, so Windows asks once, and only when there are any.
  nsExec::ExecToStack 'schtasks /Query /TN "\ONE\" /FO CSV /NH'
  Pop $0
  Pop $1
  ${If} $0 == 0
    ${UnStrContains} $2 "\ONE\" $1
    ${If} $2 != ""
      DetailPrint "Removing ONE's admin tasks (Windows asks for permission) …"
      ExecShellWait "runas" "powershell.exe" "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -Command $\"Get-ScheduledTask -TaskPath '\ONE\' -ErrorAction SilentlyContinue | Unregister-ScheduledTask -Confirm:$$false; try { $$s = New-Object -ComObject Schedule.Service; $$s.Connect(); $$s.GetFolder('\').DeleteFolder('ONE', 0) } catch {}$\"" SW_HIDE
    ${EndIf}
  ${EndIf}

  ; "Start with Windows" entry that ONE itself writes.
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "ONE"
  DeleteRegKey HKCU "${UNINST_KEY}"
  DeleteRegKey HKCU "Software\ONE"

  MessageBox MB_YESNO|MB_ICONQUESTION "Also delete ONE's settings, profiles and log?" /SD IDNO IDNO keep
    RMDir /r "$APPDATA\ONE"
    RMDir /r "$LOCALAPPDATA\ONE"
  keep:
SectionEnd
