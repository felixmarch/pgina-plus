# NSIS Installer config file for pGina Plus
#
# pGina Plus installs into the same folder, with the same service name and
# settings (HKLM\SOFTWARE\pGina3) as the original pGina, so it upgrades an
# existing pGina 3.x installation in place.
#
# Needs only a standard NSIS 3 installation. The .NET Framework 4 is checked
# in .onInit (the DotNetChecker plugin of pGina 3.x is no longer needed).
#
!include LogicLib.nsh
!include WinVer.nsh
!include x64.nsh
!include MUI2.nsh
!include FileFunc.nsh

# Optional command line switches to apply an exported configuration:
#   setup.exe /S /CONFIG="C:\deploy\pgina.xml" [/CONFIGPASSFILE="C:\deploy\pass.txt"]
# The passphrase can also be given in the environment variable PGINA_CONFIG_PASSPHRASE.
Var ConfigFile
Var ConfigPassFile
Var ServiceStopped

!define APPNAME "pGina Plus"
!define VERSION "1.0.3"
!define VERSION4 "1.0.3.0"  ; VIProductVersion needs 4 numbers

RequestExecutionLevel admin  ; Require admin rights

Name "${APPNAME} - ${VERSION}"   ; Name in title bar
OutFile "pGinaPlus-${VERSION}-setup.exe" ; Output file
# 64 bit Program Files on 64 bit Windows, Program Files on 32 bit Windows.
# Set here (not in .onGUIInit) so that silent installs (/S) and /D=... work too.
InstallDir "$PROGRAMFILES64\pGina"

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

# Language files
!insertmacro MUI_LANGUAGE "English"

VIAddVersionKey /LANG=${LANG_ENGLISH} "ProductName" "${APPNAME} Setup"
VIAddVersionKey /LANG=${LANG_ENGLISH} "CompanyName" "pGina Team"
VIAddVersionKey /LANG=${LANG_ENGLISH} "FileDescription" "pGina Plus installer"
VIAddVersionKey /LANG=${LANG_ENGLISH} "LegalCopyright" "2014 pGina Team, 2026 pGina Plus contributors"
VIAddVersionKey /LANG=${LANG_ENGLISH} "FileVersion" ${VERSION}
VIAddVersionKey /LANG=${LANG_ENGLISH} "ProductVersion" ${VERSION}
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

  # .NET Framework 4.x (always present on Windows 10 and later)
  ReadRegDWORD $0 HKLM "SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" "Install"
  ${If} $0 != 1
    MessageBox MB_OK|MB_ICONSTOP "${APPNAME} requires the .NET Framework 4 (4.8 recommended).$\r$\nInstall it from https://dotnet.microsoft.com/download/dotnet-framework and run this setup again."
    Abort
  ${EndIf}

  # The installation directory is set by InstallDir above. pGina 3.x set it in
  # .onGUIInit, which doesn't run for silent installs, so "setup.exe /S" had no
  # installation directory.
  ${If} ${RunningX64}
    SetRegView 64
  ${EndIf}

  # Optional configuration file
  StrCpy $ConfigFile ""
  StrCpy $ConfigPassFile ""
  ${GetParameters} $R0
  ClearErrors
  ${GetOptions} $R0 "/CONFIG=" $ConfigFile
  ${If} ${Errors}
    StrCpy $ConfigFile ""
  ${EndIf}
  ClearErrors
  ${GetOptions} $R0 "/CONFIGPASSFILE=" $ConfigPassFile
  ${If} ${Errors}
    StrCpy $ConfigPassFile ""
  ${EndIf}
  ClearErrors

  ${If} $ConfigFile != ""
    GetFullPathName $0 $ConfigFile
    ${If} $0 == ""
      MessageBox MB_OK|MB_ICONSTOP "The configuration file $ConfigFile was not found." /SD IDOK
      SetErrorLevel 3
      Abort
    ${EndIf}
    StrCpy $ConfigFile $0
    ${If} $ConfigPassFile != ""
      GetFullPathName $0 $ConfigPassFile
      ${If} $0 == ""
        MessageBox MB_OK|MB_ICONSTOP "The passphrase file $ConfigPassFile was not found." /SD IDOK
        SetErrorLevel 3
        Abort
      ${EndIf}
      StrCpy $ConfigPassFile $0
    ${EndIf}
  ${EndIf}
FunctionEnd

# Upgrades: the running service keeps its files open, and they can't be replaced
# then (a silent install skips them without an error).  Stop the service before
# any file is copied.  post-install starts it again.
Function StopRunningService
  StrCpy $ServiceStopped 0
  ClearErrors
  ReadRegStr $0 HKLM "SYSTEM\CurrentControlSet\Services\pGina" "ImagePath"
  ${If} ${Errors}
    Return
  ${EndIf}

  DetailPrint "Stopping the pGina service..."
  # exit code 0 only if the service was running and is stopped now
  nsExec::Exec '"$SYSDIR\net.exe" stop pGina /y'
  Pop $0
  ${If} $0 == 0
    StrCpy $ServiceStopped 1
  ${EndIf}

  # The process may need a moment to release its files.
  StrCpy $2 0
  ${DoWhile} $2 < 60
    ${IfNot} ${FileExists} "$INSTDIR\pGina.Service.ServiceHost.exe"
      Return
    ${EndIf}
    ClearErrors
    FileOpen $1 "$INSTDIR\pGina.Service.ServiceHost.exe" a
    ${IfNot} ${Errors}
      FileClose $1
      Return
    ${EndIf}
    Sleep 500
    IntOp $2 $2 + 1
  ${Loop}

  MessageBox MB_OK|MB_ICONSTOP "The pGina service in $INSTDIR is still running and could not be stopped. Stop it and run this setup again." /SD IDOK
  SetErrorLevel 4
  Abort "The pGina service could not be stopped."
FunctionEnd

#############################################
# Sections                                  #
#############################################


Section "pGina Plus" InstallpGina 
  SectionIn RO ; Make this option read-only

  Call StopRunningService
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
  # Optional libraries of the MySQL plugins, outside the plugin directories
  SetOutPath $INSTDIR\lib\mysql
  File "..\..\Plugins\lib\mysql-modern\*.dll"
  File "..\..\Plugins\lib\mysql-modern\*.txt"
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
  ${If} $ConfigFile == ""
    ExecWait '"$INSTDIR\pGina.InstallUtil.exe" post-install'
  ${Else}
    StrCpy $1 '"$INSTDIR\pGina.InstallUtil.exe" post-install --config "$ConfigFile"'
    ${If} $ConfigPassFile != ""
      StrCpy $1 '$1 --passphrase-file "$ConfigPassFile"'
    ${EndIf}
    ClearErrors
    ExecWait $1 $0
    ${If} ${Errors}
      StrCpy $0 1
    ${EndIf}
    ${If} $0 != 0
      # don't leave an upgraded installation without its service
      ${If} $ServiceStopped == 1
        nsExec::Exec '"$SYSDIR\net.exe" start pGina'
        Pop $1
      ${EndIf}
      MessageBox MB_OK|MB_ICONSTOP "The configuration file $ConfigFile could not be applied (error $0). See $INSTDIR\log for details." /SD IDOK
      SetErrorLevel $0
      Abort "The configuration file could not be applied (error $0)."
    ${EndIf}
  ${EndIf}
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
  Delete $INSTDIR\lib\mysql\*.dll
  Delete $INSTDIR\lib\mysql\*.txt
  RmDir $INSTDIR\lib\mysql
  RmDir $INSTDIR\lib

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
LangString DESC_InstallpGina ${LANG_ENGLISH} "Install pGina Plus (required)."
LangString DESC_InstallCorePlugins ${LANG_ENGLISH} "Install the core plugins."
LangString DESC_InstallContribPlugins ${LANG_ENGLISH} "Install community contributed plugins (Kerberos, HttpAuth, SSHAuth, MultiEmail, scripting, pgSMB2, ...). They are disabled until enabled in the configuration."
LangString DESC_InstallVCRedist ${LANG_ENGLISH} "Visual C++ runtime 2015-2026, required by the credential provider. Nothing changes if it is already installed."

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${InstallpGina} $(DESC_InstallpGina)
  !insertmacro MUI_DESCRIPTION_TEXT ${InstallCorePlugins} $(DESC_InstallCorePlugins)
  !insertmacro MUI_DESCRIPTION_TEXT ${InstallContribPlugins} $(DESC_InstallContribPlugins)
  !insertmacro MUI_DESCRIPTION_TEXT ${InstallVCRedist} $(DESC_InstallVCRedist)
!insertmacro MUI_FUNCTION_DESCRIPTION_END


