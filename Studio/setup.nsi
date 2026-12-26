Unicode True
!include "MUI2.nsh"
Name "Certificate Studio"
OutFile "../CertificateStudio-Setup.exe"
InstallDir "$LOCALAPPDATA\Programs\Certificate Studio"
RequestExecutionLevel user
SetCompressor lzma
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"
Section
 SetOutPath "$INSTDIR\App"
 File /r "../publish/*"
 SetOutPath "$INSTDIR\Examples"
 SetOverwrite off
 File /r "../Examples/*"
 SetOverwrite on
 SetOutPath "$INSTDIR"
 File "../Manual.txt"
 File "../Notices.txt"
 WriteUninstaller "$INSTDIR\Uninstall.exe"
 CreateDirectory "$SMPROGRAMS\Certificate Studio"
 CreateShortcut "$SMPROGRAMS\Certificate Studio\Certificate Studio.lnk" "$INSTDIR\App\CertificateStudio.exe"
 CreateShortcut "$SMPROGRAMS\Certificate Studio\User manual.lnk" "$INSTDIR\Manual.txt"
 CreateShortcut "$SMPROGRAMS\Certificate Studio\Examples.lnk" "$INSTDIR\Examples"
 CreateShortcut "$DESKTOP\Certificate Studio.lnk" "$INSTDIR\App\CertificateStudio.exe"
 WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\CertificateStudio" "DisplayName" "Certificate Studio"
 WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\CertificateStudio" "DisplayVersion" "1.3.0"
 WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\CertificateStudio" "UninstallString" '"$INSTDIR\Uninstall.exe"'
SectionEnd
Section "Uninstall"
 Delete "$DESKTOP\Certificate Studio.lnk"
 Delete "$SMPROGRAMS\Certificate Studio\Certificate Studio.lnk"
 Delete "$SMPROGRAMS\Certificate Studio\User manual.lnk"
 Delete "$SMPROGRAMS\Certificate Studio\Examples.lnk"
 RMDir "$SMPROGRAMS\Certificate Studio"
 DeleteRegKey HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\CertificateStudio"
 RMDir /r "$INSTDIR\App"
 Delete "$INSTDIR\Manual.txt"
 Delete "$INSTDIR\Notices.txt"
 Delete "$INSTDIR\Uninstall.exe"
 RMDir "$INSTDIR"
SectionEnd
