# NSIS Installer config file for pGina plus
#
# pGina plus installs into the same folder, with the same service name and
# settings (HKLM\SOFTWARE\pGina3) as the original pGina, so it upgrades an
# existing pGina 3.x installation in place.
#
# Requires DotNetChecker plugin from: https://github.com/ProjectHuman/NsisDotNetChecker
#
!include LogicLib.nsh
!include WinVer.nsh
!include x64.nsh
!include DotNetChecker.nsh
!include MUI2.nsh

!define APPNAME "pGina plus"
!define VERSION "1.0.0"
!define VERSION4 "1.0.0.0"  ; VIProductVersion needs 4 numbers

RequestExecutionLevel admin  ; Require admin rights

Name "${APPNAME} - ${VERSION}"   ; Name in title bar
OutFile "pGinaPlus-${VERSION}-setup.exe" ; Output file

# UI configuration
!define MUI_ABORTWARNING
!define MUI_ICON "..\..\pGina\src\Configuration\Resources\pginaicon_redcircle.ico"
!define MUI_WELCOMEFINISHPAGE_BITMAP "images\welcome-finish.bmp"
!define MUI_UNWELCOMEFINISHPAGE_BITMAP "images\welcome-finish.bmp"
!define MUI_COMPONENTSPAGE_SMALLDESC

# Installer pages
!define MUI_PAGE_HEADER_TEXT "Install ${APPNAME} ${VERSION}"
!define MUI_WELCOMEPAGE_TITLE "Install ${APPNAME} ${VERSION}"
!insertmacro MUI_PAGE_WELCOME 
!insertmacro MUI_PAGE_LICENSE ..\..\LICENSE
!insertmacro MUI_PAGE_DIRECTORY 
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_WELCOME
!insertmacro MUI_UNPAGE_COMPONENTS
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES

# Custom function callbacks
!define MUI_CUSTOMFUNCTION_GUIINIT GuiInit

# Language files
!insertmacro MUI_LANGUAGE "English"

VIAddVersionKey /LANG=${LANG_ENGLISH} "ProductName" "${APPNAME} Setup"
VIAddVersionKey /LANG=${LANG_ENGLISH} "CompanyName" "pGina Team"
VIAddVersionKey /LANG=${LANG_ENGLISH} "FileDescription" "pGina plus installer"
VIAddVersionKey /LANG=${LANG_ENGLISH} "LegalCopyright" "2014 pGina Team, 2026 pGina plus contributors"
VIAddVersionKey /LANG=${LANG_ENGLISH} "FileVersion" ${VERSION}
VIProductVersion ${VERSION4}

########################
# Functions            #
########################
Function .onInit
  # The native parts are built with the Visual Studio 2026 toolset (v145), which
  # can't target Windows XP / Vista, so only the credential provider is installed.
  ${IfNot} ${AtLeastWin7}
    MessageBox MB_OK|MB_ICONSTOP "${APPNAME} requires Windows 7 or later (Windows 10 or later recommended)."
    Abort
  ${EndIf}
FunctionEnd

Function GuiInit
  # Determine the installation directory.  If were 64 bit, use
  # PROGRAMFILES64, otherwise, use PROGRAMFILES. 
  ${If} ${RunningX64}
    StrCpy $INSTDIR "$PROGRAMFILES64\pGina"
    SetRegView 64
  ${Else}
    StrCpy $INSTDIR "$PROGRAMFILES\pGina"
  ${EndIf}
FunctionEnd

#############################################
# Sections                                  #
#############################################

Section -Prerequisites
  # Check for and install .NET 4
  !insertmacro CheckNetFramework 40Full
SectionEnd

Section "pGina plus" InstallpGina 
  SectionIn RO ; Make this option read-only

  SetOutPath $INSTDIR
  File "..\..\pGina\src\bin\*.exe"
  File "..\..\pGina\src\bin\*.dll"
  File "..\..\pGina\src\bin\log4net.xml"
  File "..\..\pGina\src\bin\*.config"

  # Credential provider (Windows 7 and later, .onInit refuses older systems)
  SetOutPath $INSTDIR\Win32
  File "..\..\pGina\src\bin\Win32\pGinaCredentialProvider.dll"
  SetOutPath $INSTDIR\x64
  File "..\..\pGina\src\bin\x64\pGinaCredentialProvider.dll"

   WriteUninstaller "$INSTDIR\pGina-Uninstall.exe"
SectionEnd

Section "Core plugins" InstallCorePlugins
  SetOutPath $INSTDIR\Plugins\Core
  File "..\..\Plugins\Core\bin\*.dll"
SectionEnd

Section "Contributed plugins" InstallContribPlugins
  SetOutPath $INSTDIR\Plugins\Contrib
  File "..\..\Plugins\Contrib\bin\*.dll"
  # helper programs of contributed plugins (e.g. proquota.exe of pgSMB2)
  File /nonfatal "..\..\Plugins\Contrib\bin\*.exe"
SectionEnd

Section "Visual C++ runtime (2015-2026)" InstallVCRedist
  # Required by the credential provider and the native plugin helpers.
  # Copy vc_redist.x86.exe and vc_redist.x64.exe from the Visual Studio folder
  # VC\Redist\MSVC\v145 into this folder before building the installer.
  # 64 bit Windows needs both: 32 bit programs (CredUI) load the 32 bit
  # credential provider. Nothing changes if the runtime is already installed.
  InitPluginsDir
  SetOutPath $PLUGINSDIR
  File "vc_redist.x86.exe"
  ExecWait '"$PLUGINSDIR\vc_redist.x86.exe" /install /quiet /norestart'
  ${If} ${RunningX64}
    File "vc_redist.x64.exe"
    ExecWait '"$PLUGINSDIR\vc_redist.x64.exe" /install /quiet /norestart'
  ${EndIf}
SectionEnd

Section ; Run installer script
  SetOutPath $INSTDIR
  ExecWait '"$INSTDIR\pGina.InstallUtil.exe" post-install'
SectionEnd

Section "un.pGina" ; Uninstall pGina
  ${If} ${RunningX64}
    SetRegView 64
  ${EndIf}

  SetOutPath $INSTDIR
  ExecWait '"$INSTDIR\pGina.InstallUtil.exe" post-uninstall'
  Delete $INSTDIR\*.exe
  Delete $INSTDIR\*.dll
  Delete $INSTDIR\log4net.xml
  Delete $INSTDIR\*.config
  Delete $INSTDIR\*.InstallLog

  # Delete plugins
  Delete $INSTDIR\Plugins\Core\*.dll
  RmDir $INSTDIR\Plugins\Core
  Delete $INSTDIR\Plugins\Contrib\*.dll
  Delete $INSTDIR\Plugins\Contrib\*.exe
  RmDir $INSTDIR\Plugins\Contrib
  RmDir $INSTDIR\Plugins

  ${If} ${AtLeastWin7}
    Delete "$INSTDIR\Win32\pGinaCredentialProvider.dll"
    Delete "$INSTDIR\x64\pGinaCredentialProvider.dll"
  ${Else}
    Delete "$INSTDIR\Win32\pGinaGINA.dll"
    Delete "$INSTDIR\x64\pGinaGINA.dll"
  ${EndIf}
  RmDir $INSTDIR\Win32
  RmDir $INSTDIR\x64
SectionEnd

Section "un.Delete pGina configuration"
  DeleteRegKey HKLM "SOFTWARE\pGina3"
SectionEnd

Section "un.Delete pGina logs"
  Delete $INSTDIR\log\*.txt
  RmDir $INSTDIR\log
SectionEnd

Section "un."
  RmDir $INSTDIR
SectionEnd

#######################################
# Descriptions
#######################################
LangString DESC_InstallpGina ${LANG_ENGLISH} "Install pGina plus (required)."
LangString DESC_InstallCorePlugins ${LANG_ENGLISH} "Install the core plugins."
LangString DESC_InstallContribPlugins ${LANG_ENGLISH} "Install community contributed plugins (Kerberos, HttpAuth, SSHAuth, MultiEmail, scripting, pgSMB2, ...). They are disabled until enabled in the configuration."
LangString DESC_InstallVCRedist ${LANG_ENGLISH} "Visual C++ runtime 2015-2026, required by the credential provider. Nothing changes if it is already installed."

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${InstallpGina} $(DESC_InstallpGina)
  !insertmacro MUI_DESCRIPTION_TEXT ${InstallCorePlugins} $(DESC_InstallCorePlugins)
  !insertmacro MUI_DESCRIPTION_TEXT ${InstallContribPlugins} $(DESC_InstallContribPlugins)
  !insertmacro MUI_DESCRIPTION_TEXT ${InstallVCRedist} $(DESC_InstallVCRedist)
!insertmacro MUI_FUNCTION_DESCRIPTION_END


