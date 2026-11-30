Unicode true
ManifestDPIAware true
RequestExecutionLevel user
!include "MUI2.nsh"
!include "x64.nsh"
Name "趴趴小狗"
OutFile "PapaPup-1.3.0-Windows-x64-Setup.exe"
InstallDir "$LOCALAPPDATA\PapaPup"
Icon "dog.ico"
UninstallIcon "dog.ico"
ShowInstDetails show
ShowUninstDetails show
SetCompressor /SOLID lzma
VIProductVersion "1.3.0.0"
VIAddVersionKey /LANG=2052 "ProductName" "趴趴小狗"
VIAddVersionKey /LANG=2052 "FileDescription" "趴趴小狗 Windows x64 安装程序"
VIAddVersionKey /LANG=2052 "FileVersion" "1.3.0"
VIAddVersionKey /LANG=2052 "ProductVersion" "1.3.0"
VIAddVersionKey /LANG=2052 "CompanyName" "PapaPup"
VIAddVersionKey /LANG=2052 "LegalCopyright" "PapaPup contributors"

!define MUI_WELCOMEPAGE_TITLE "安装趴趴小狗"
!define MUI_WELCOMEPAGE_TEXT "这只小狗会在桌面陪你打字。安装到当前账户后，可以从桌面或开始菜单启动。"
!define MUI_FINISHPAGE_RUN "$INSTDIR\PapaPup.exe"
!define MUI_FINISHPAGE_RUN_TEXT "启动趴趴小狗"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "SimpChinese"

Function .onInit
    ${IfNot} ${RunningX64}
        MessageBox MB_OK|MB_ICONSTOP "这个安装包适用于 64 位 Windows。"
        SetErrorLevel 2
        Abort
    ${EndIf}
FunctionEnd

!macro StopPet prefix
Function ${prefix}ClosePet
    FindWindow $0 "" "趴趴小狗"
    StrCmp $0 0 finished
    SendMessage $0 ${WM_CLOSE} 0 0 /TIMEOUT=1500
    StrCpy $1 0
    waiting:
        Sleep 200
        FindWindow $0 "" "趴趴小狗"
        StrCmp $0 0 finished
        IntOp $1 $1 + 1
        IntCmp $1 15 busy waiting busy
    busy:
        IfSilent +2
        MessageBox MB_OK|MB_ICONEXCLAMATION "请先从托盘菜单退出趴趴小狗，再运行安装或卸载程序。"
        SetErrorLevel 3
        Abort
    finished:
FunctionEnd
!macroend
!insertmacro StopPet ""
!insertmacro StopPet "un."

Section
    SetShellVarContext current
    Call ClosePet
    SetOutPath "$INSTDIR"
    File "PapaPup.exe"
    File "KuroCat-LICENSE.txt"
    File /oname=PapaPup-LICENSE.txt "LICENSE"
    File "使用说明.txt"
    WriteUninstaller "$INSTDIR\Uninstall.exe"
    CreateShortCut "$DESKTOP\趴趴小狗.lnk" "$INSTDIR\PapaPup.exe" "" "$INSTDIR\PapaPup.exe" 0
    CreateShortCut "$SMPROGRAMS\趴趴小狗.lnk" "$INSTDIR\PapaPup.exe" "" "$INSTDIR\PapaPup.exe" 0
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\PapaPup" "DisplayName" "趴趴小狗"
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\PapaPup" "DisplayVersion" "1.3.0"
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\PapaPup" "InstallLocation" "$INSTDIR"
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\PapaPup" "DisplayIcon" "$INSTDIR\PapaPup.exe"
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\PapaPup" "UninstallString" '"$INSTDIR\Uninstall.exe"'
    WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\PapaPup" "NoModify" 1
    WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\PapaPup" "NoRepair" 1
SectionEnd

Section "Uninstall"
    SetShellVarContext current
    Call un.ClosePet
    Delete "$DESKTOP\趴趴小狗.lnk"
    Delete "$SMPROGRAMS\趴趴小狗.lnk"
    Delete "$INSTDIR\PapaPup.exe"
    Delete "$INSTDIR\KuroCat-LICENSE.txt"
    Delete "$INSTDIR\PapaPup-LICENSE.txt"
    Delete "$INSTDIR\使用说明.txt"
    Delete "$INSTDIR\Uninstall.exe"
    DeleteRegKey HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\PapaPup"
    RMDir "$INSTDIR"
SectionEnd