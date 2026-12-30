<#
.SYNOPSIS
  pGina Plus installer smoke test: silent install, checks, silent uninstall, checks.

.DESCRIPTION
  INSTALLS pGina Plus ON THIS COMPUTER, including the credential provider that
  replaces the Windows logon tiles, and uninstalls it again. Meant for the GitHub
  Actions runner (a fresh virtual machine for every run) or a disposable test VM.
  It refuses to run anywhere else unless -Force is given.

  Checks after the install:
    * files in Program Files\pGina, credential provider in System32/SysWOW64
    * the pGina service is installed, automatic, running, and its pipe exists
    * the credential provider is registered (64 and 32 bit) and works: it is
      created through COM and asked for its logon tiles
    * the service wrote the default settings, and every pGina Plus feature is
      off by default (opt-in), with only LocalMachine enabled as in pGina 3.x
    * the service log reports the expected version
    * configuration export and import work, the optional features can be enabled
      and the service restarts after a crash
  Checks after the uninstall: service, credential provider, files and settings removed.
  Finally a second install with /CONFIG= applies a configuration file.

  Windows PowerShell 5.1 (powershell.exe), run as administrator.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File Tests\InstallerSmokeTest.ps1 -Installer Installer\nsis\pGinaPlus-1.0.3-setup.exe
#>
param(
    [string]$Installer,
    [switch]$Force
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2

$InGitHub = $env:GITHUB_ACTIONS -eq 'true'
if (-not $InGitHub -and -not $Force) {
    throw 'This test installs pGina Plus (credential provider and service) on this computer. Run it only on a disposable VM, with -Force.'
}
$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Run as administrator.' }
if (-not [Environment]::Is64BitProcess) { throw 'Run the 64 bit PowerShell.' }

$Root = Split-Path -Parent $PSScriptRoot
if (-not $Installer) {
    $Installer = Get-ChildItem (Join-Path $Root 'Installer\nsis\pGinaPlus-*-setup.exe') | Sort-Object LastWriteTime | Select-Object -Last 1 -ExpandProperty FullName
}
$Installer = (Resolve-Path $Installer).Path
$Version = (Get-Item $Installer).VersionInfo.ProductVersion

$ProductName = 'pGina Plus'
$InstallDir = Join-Path $env:ProgramFiles 'pGina'
$CpGuid = '{d0befefb-3d2c-44da-bbad-3b2d04557246}'
$LocalMachinePlugin = '12FA152D-A2E3-4C8D-9535-5DCD49DFCB6D'
$SettingsKey = 'HKLM:\SOFTWARE\pGina3'
$LogCopy = Join-Path $env:TEMP 'pgina-smoke-test-logs'

$script:Failures = New-Object System.Collections.Generic.List[string]
$script:Checks = 0
$script:Section = ''

function Section([string]$Name) { $script:Section = $Name; Write-Host ''; Write-Host "== $Name" }

function Check([string]$Name, [bool]$Ok, [string]$Detail = '') {
    $script:Checks++
    if ($Ok) { Write-Host "  ok    $Name"; return }
    $text = if ($Detail) { "${Name}: $Detail" } else { $Name }
    $script:Failures.Add("$($script:Section): $text")
    Write-Host "  FAIL  $text"
    if ($InGitHub) { Write-Host "::error title=Installer smoke test::$text" }
}

function CheckEqual([string]$Name, $Expected, $Actual) {
    Check $Name ("$Expected" -ceq "$Actual") "expected <$Expected>, got <$Actual>"
}

function WaitFor([scriptblock]$Condition, [int]$Seconds = 60) {
    $deadline = (Get-Date).AddSeconds($Seconds)
    do {
        try { if (& $Condition) { return $true } } catch { }
        Start-Sleep -Milliseconds 500
    } while ((Get-Date) -lt $deadline)
    return $false
}

function RegValue([string]$Path, [string]$Name) {
    $item = Get-ItemProperty -Path $Path -Name $Name -ErrorAction SilentlyContinue
    if ($null -eq $item) { return $null }
    return $item.$Name
}

function PeMachine([string]$Path) {
    $bytes = [IO.File]::ReadAllBytes($Path)
    $pe = [BitConverter]::ToInt32($bytes, 0x3c)
    switch ([BitConverter]::ToUInt16($bytes, $pe + 4)) {
        0x014c { 'x86' } 0x8664 { 'x64' } default { 'unknown' }
    }
}

# Runs a script in a separate Windows PowerShell (64 or 32 bit) with a timeout and
# returns its output lines; a hanging or crashing credential provider can't take
# the test down.
function RunIsolated([string]$PowerShell, [string]$Script, [int]$TimeoutSeconds = 120) {
    $file = Join-Path $env:TEMP ("pgina-smoke-" + [guid]::NewGuid() + ".ps1")
    $out = "$file.out"
    Set-Content -Path $file -Value $Script -Encoding UTF8
    try {
        $p = Start-Process -FilePath $PowerShell -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $file) `
            -RedirectStandardOutput $out -RedirectStandardError "$out.err" -NoNewWindow -PassThru
        $null = $p.Handle   # without it, ExitCode stays empty for Start-Process -PassThru
        if (-not $p.WaitForExit($TimeoutSeconds * 1000)) {
            $p.Kill()
            return @("TIMEOUT after $TimeoutSeconds s")
        }
        $lines = @(Get-Content $out -ErrorAction SilentlyContinue) + @(Get-Content "$out.err" -ErrorAction SilentlyContinue)
        return @($lines + "EXIT=$($p.ExitCode)")
    }
    finally {
        Remove-Item $file, $out, "$out.err" -ErrorAction SilentlyContinue
    }
}

function ShowLogs {
    Get-ChildItem $LogCopy -Filter *.txt -ErrorAction SilentlyContinue | ForEach-Object {
        Write-Host ''
        Write-Host "---- $($_.FullName) (last 60 lines)"
        Get-Content $_.FullName -Tail 60 | ForEach-Object { Write-Host "  $_" }
    }
}

Write-Host "pGina Plus installer smoke test"
Write-Host "Installer: $Installer"
Write-Host "Version:   $Version"

# ---------------------------------------------------------------------------
Section 'Preconditions'
Check 'pGina is not installed yet' ($null -eq (Get-Service pGina -ErrorAction SilentlyContinue)) 'the pGina service already exists'
Check 'installer version is x.y.z' ($Version -match '^\d+\.\d+\.\d+$') "got $Version"

# ---------------------------------------------------------------------------
Section 'Silent install'
$p = Start-Process -FilePath $Installer -ArgumentList '/S' -Wait -PassThru
CheckEqual 'installer exit code' 0 $p.ExitCode

foreach ($f in @('pGina.Service.ServiceHost.exe', 'pGina.Configuration.exe', 'pGina.Core.dll', 'pGina.Shared.dll', 'Abstractions.dll',
                 'pGina.InstallUtil.exe', 'log4net.config', 'pGina-Uninstall.exe',
                 'x64\pGinaCredentialProvider.dll', 'Win32\pGinaCredentialProvider.dll',
                 'Plugins\Core\pGina.Plugin.LocalMachine.dll', 'Plugins\Core\pGina.Plugin.Ldap.dll',
                 'Plugins\Contrib\pGina.Plugin.scripting.dll', 'Plugins\Contrib\authdllx64.dll',
                 'Plugins\Contrib\SSHAuthNative.dll', 'Plugins\Contrib\SSHAuthNativex64.dll',
                 'lib\mysql\MySqlConnector.dll', 'lib\mysql\BCrypt.Net-Next.dll')) {
    Check "file $f" (Test-Path (Join-Path $InstallDir $f))
}
CheckEqual 'installed pGina.Core.dll version' $Version (Get-Item (Join-Path $InstallDir 'pGina.Core.dll')).VersionInfo.ProductVersion

# ---------------------------------------------------------------------------
Section 'Service'
$svc = Get-CimInstance Win32_Service -Filter "Name='pGina'"
Check 'service pGina is installed' ($null -ne $svc)
if ($svc) {
    CheckEqual 'start mode' 'Auto' $svc.StartMode
    Check 'service executable' ($svc.PathName -like "*$InstallDir\pGina.Service.ServiceHost.exe*") $svc.PathName
}
Check 'service is running' (WaitFor { (Get-Service pGina).Status -eq 'Running' })
Check 'service pipe \\.\pipe\pGinaPipe exists' (WaitFor { [IO.Directory]::GetFiles('\\.\pipe\') -contains '\\.\pipe\pGinaPipe' })

# ---------------------------------------------------------------------------
Section 'Credential provider registration'
$cp64 = Join-Path $env:windir 'System32\pGinaCredentialProvider.dll'
$cp32 = Join-Path $env:windir 'SysWOW64\pGinaCredentialProvider.dll'
foreach ($cp in @(@{ Path = $cp64; Machine = 'x64' }, @{ Path = $cp32; Machine = 'x86' })) {
    if (Test-Path $cp.Path) {
        $vi = (Get-Item $cp.Path).VersionInfo
        CheckEqual "$($cp.Path) machine" $cp.Machine (PeMachine $cp.Path)
        CheckEqual "$($cp.Path) product" $ProductName $vi.ProductName
        CheckEqual "$($cp.Path) version" $Version $vi.ProductVersion
    } else {
        Check "$($cp.Path) exists" $false
    }
}
$cpKey = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Authentication\Credential Providers\$CpGuid"
$cpKey32 = "HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Authentication\Credential Providers\$CpGuid"
$clsid = "Registry::HKEY_CLASSES_ROOT\CLSID\$CpGuid\InprocServer32"
CheckEqual 'credential provider registered (64 bit)' 'pGinaCredentialProvider' (RegValue $cpKey '(default)')
CheckEqual 'credential provider registered (32 bit)' 'pGinaCredentialProvider' (RegValue $cpKey32 '(default)')
CheckEqual 'CLSID InprocServer32' 'pGinaCredentialProvider' (RegValue $clsid '(default)')
CheckEqual 'CLSID ThreadingModel' 'Apartment' (RegValue $clsid 'ThreadingModel')

# ---------------------------------------------------------------------------
Section 'Credential provider works'
# 64 bit: create the provider like LogonUI does and ask it for its logon tiles.
# This loads the DLL with its dependencies (VC++ runtime) and talks to the service.
$cpTest = @'
$ErrorActionPreference = 'Stop'
Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

[ComImport, Guid("d27c3481-5a1c-45b2-8aaa-c20ebbe8229e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface ICredentialProvider {
    [PreserveSig] int SetUsageScenario(int cpus, uint flags);
    [PreserveSig] int SetSerialization(IntPtr serialization);
    [PreserveSig] int Advise(IntPtr events, UIntPtr context);
    [PreserveSig] int UnAdvise();
    [PreserveSig] int GetFieldDescriptorCount(out uint count);
    [PreserveSig] int GetFieldDescriptorAt(uint index, out IntPtr descriptor);
    [PreserveSig] int GetCredentialCount(out uint count, out uint defaultIndex, out int autoLogon);
    [PreserveSig] int GetCredentialAt(uint index, [MarshalAs(UnmanagedType.IUnknown)] out object credential);
}

public static class CpTest {
    [DllImport("ole32.dll")]
    static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, uint context, ref Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out object instance);

    // pGina's class factory only hands out ICredentialProvider and
    // ICredentialProviderFilter (like LogonUI asks for them), not IUnknown.
    static object Create(string iid, List<string> lines, string name) {
        Guid clsid = new Guid("d0befefb-3d2c-44da-bbad-3b2d04557246");
        Guid riid = new Guid(iid);
        object instance;
        int hr = CoCreateInstance(ref clsid, IntPtr.Zero, 1 /* CLSCTX_INPROC_SERVER */, ref riid, out instance);
        lines.Add(name + "=" + hr);
        return instance;
    }

    public static string[] Run() {
        List<string> lines = new List<string>();
        object filter = Create("a5da53f9-d475-4080-a120-910c4a739880", lines, "CreateFilter");
        if (filter != null) Marshal.ReleaseComObject(filter);
        object provider = Create("d27c3481-5a1c-45b2-8aaa-c20ebbe8229e", lines, "CreateProvider");
        ICredentialProvider cp = (ICredentialProvider)provider;
        lines.Add("SetUsageScenario=" + cp.SetUsageScenario(1, 0));   // CPUS_LOGON
        uint fields;
        lines.Add("GetFieldDescriptorCount=" + cp.GetFieldDescriptorCount(out fields));
        lines.Add("Fields=" + fields);
        uint count, defaultIndex;
        int autoLogon;
        lines.Add("GetCredentialCount=" + cp.GetCredentialCount(out count, out defaultIndex, out autoLogon));
        lines.Add("Credentials=" + count);
        object credential;
        lines.Add("GetCredentialAt=" + cp.GetCredentialAt(0, out credential));
        lines.Add("Credential=" + (credential != null));
        if (credential != null) Marshal.ReleaseComObject(credential);
        Marshal.ReleaseComObject(provider);
        lines.Add("DONE");
        return lines.ToArray();
    }
}
"@
[CpTest]::Run()
'@
$result = RunIsolated (Join-Path $env:windir 'System32\WindowsPowerShell\v1.0\powershell.exe') $cpTest
$result | ForEach-Object { Write-Host "        $_" }
$get = { param($k) ($result | Where-Object { $_ -like "$k=*" } | Select-Object -First 1) -replace "^$k=", '' }
CheckEqual '64 bit: create ICredentialProviderFilter' '0' (& $get 'CreateFilter')
CheckEqual '64 bit: create ICredentialProvider' '0' (& $get 'CreateProvider')
CheckEqual '64 bit: SetUsageScenario(CPUS_LOGON)' '0' (& $get 'SetUsageScenario')
CheckEqual '64 bit: GetFieldDescriptorCount' '0' (& $get 'GetFieldDescriptorCount')
Check '64 bit: logon tile has fields' ([int](& $get 'Fields') -gt 0) "fields: $(& $get 'Fields')"
CheckEqual '64 bit: GetCredentialCount' '0' (& $get 'GetCredentialCount')
CheckEqual '64 bit: one credential (tile)' '1' (& $get 'Credentials')
CheckEqual '64 bit: GetCredentialAt(0)' '0' (& $get 'GetCredentialAt')
CheckEqual '64 bit: credential object' 'True' (& $get 'Credential')
Check '64 bit: test process finished' ($result -contains 'DONE') (($result | Select-Object -Last 5) -join ' | ')

# 32 bit (used by 32 bit programs through CredUI): the DLL and its runtime load
$loadTest = @'
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class Native {
    [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)] public static extern IntPtr LoadLibrary(string file);
    [DllImport("kernel32", CharSet = CharSet.Ansi)] public static extern IntPtr GetProcAddress(IntPtr module, string name);
}
"@
$h = [Native]::LoadLibrary("$env:windir\SysWOW64\pGinaCredentialProvider.dll")
"Loaded=" + ($h -ne [IntPtr]::Zero) + " error " + [Runtime.InteropServices.Marshal]::GetLastWin32Error()
"DllGetClassObject=" + ([Native]::GetProcAddress($h, "DllGetClassObject") -ne [IntPtr]::Zero)
"DllCanUnloadNow=" + ([Native]::GetProcAddress($h, "DllCanUnloadNow") -ne [IntPtr]::Zero)
'@
$result = RunIsolated (Join-Path $env:windir 'SysWOW64\WindowsPowerShell\v1.0\powershell.exe') $loadTest
$result | ForEach-Object { Write-Host "        $_" }
Check '32 bit: DLL loads' (($result | Where-Object { $_ -like 'Loaded=True*' }) -ne $null) ($result -join ' | ')
Check '32 bit: exports DllGetClassObject' ($result -contains 'DllGetClassObject=True')
Check '32 bit: exports DllCanUnloadNow' ($result -contains 'DllCanUnloadNow=True')

# ---------------------------------------------------------------------------
Section 'Default settings (all new features off)'
Check 'service wrote the default settings' (WaitFor { $null -ne (RegValue $SettingsKey 'LastUsernameEnable') })
# bool settings are stored as the strings True/False
$expected = [ordered]@{
    'LastUsernameEnable'          = 'False'
    'EnableDomainLogon'           = 'False'
    'PreferLocalAuthentication'   = 'False'
    'SkipPluginsForLocalAccounts' = 'False'
    'PreshutdownTimeoutMinutes'   = '0'
    'notify_smtp'                 = ''
    'notify_email'                = ''
    'GinaPassthru'                = 'False'
    'HideUsernameField'           = 'False'
    'HidePasswordField'           = 'False'
    'ShowServiceStatusInLogonUi'  = 'True'
    'ServicePipeName'             = 'pGinaPipe'
    'Motd'                        = "$ProductName %v"
    'UseSystemDefaultTls'         = 'False'
    'OfflineLogon'                = 'False'
    'OfflineLogonDays'            = '14'
    'AuditEvents'                 = 'False'
    'LogRotation'                 = 'False'
    'LogRotationMaxSizeMB'        = '10'
    'LogRotationMaxFiles'         = '5'
    'ServiceAutoRestart'          = 'False'
    'ServiceAutoRestartDelaySeconds' = '10'
    # only the LocalMachine plugin is enabled, for authentication and gateway (2 + 8), as in pGina 3.x
    $LocalMachinePlugin           = '10'
}
foreach ($name in $expected.Keys) {
    CheckEqual "setting $name" $expected[$name] (RegValue $SettingsKey $name)
}
CheckEqual 'authentication plugins' $LocalMachinePlugin ((RegValue $SettingsKey 'IPluginAuthentication_Order') -join ',')
CheckEqual 'gateway plugins' $LocalMachinePlugin ((RegValue $SettingsKey 'IPluginAuthenticationGateway_Order') -join ',')
foreach ($stage in @('IPluginAuthorization_Order', 'IPluginEventNotifications_Order', 'IPluginChangePassword_Order')) {
    $value = RegValue $SettingsKey $stage
    CheckEqual "no plugins for $stage" '' (@($value) -join ',')
}

# ---------------------------------------------------------------------------
Section 'Service log'
$log = Get-ChildItem (Join-Path $InstallDir 'log') -Filter *.txt -ErrorAction SilentlyContinue |
    Where-Object { $_.Name -like '*Service*' } | Select-Object -First 1
Check 'service log exists' ($null -ne $log)
if ($log) {
    $text = Get-Content $log.FullName -Raw
    Check "log: Starting service: $ProductName $Version" ($text -like "*Starting service: $ProductName $Version (plugin API 3.2.4.1)*")
}

# ---------------------------------------------------------------------------
Section 'Optional features'
function InstallUtil([string[]]$Arguments) {
    $out = Join-Path $env:TEMP 'pgina-smoke-installutil.txt'
    $quoted = @($Arguments | ForEach-Object { '"' + $_ + '"' })
    $proc = Start-Process -FilePath (Join-Path $InstallDir 'pGina.InstallUtil.exe') -ArgumentList $quoted -WorkingDirectory $InstallDir `
        -RedirectStandardOutput $out -NoNewWindow -PassThru
    $null = $proc.Handle
    if (-not $proc.WaitForExit(120000)) { $proc.Kill(); return -1 }
    Get-Content $out -ErrorAction SilentlyContinue | ForEach-Object { Write-Host "        $_" }
    return $proc.ExitCode
}
function RecoveryActions { @(cmd.exe /c 'sc.exe qfailure pGina 2>&1') -join "`n" }

Check 'no automatic service restart by default' ((RecoveryActions) -notmatch 'RESTART') (RecoveryActions)

$work = Join-Path $env:TEMP ('pgina smoke ' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $work | Out-Null
$exported = Join-Path $work 'export.xml'
$passFile = Join-Path $work 'pass.txt'
$wrongFile = Join-Path $work 'wrong.txt'
Set-Content $passFile 'smoke-test-passphrase' -Encoding ascii
Set-Content $wrongFile 'another-passphrase' -Encoding ascii

CheckEqual 'export-config' 0 (InstallUtil @('export-config', $exported, '--passphrase-file', $passFile))
CheckEqual 'check-config' 0 (InstallUtil @('check-config', $exported, '--passphrase-file', $passFile))
CheckEqual 'check-config with a wrong passphrase' 3 (InstallUtil @('check-config', $exported, '--passphrase-file', $wrongFile))
CheckEqual 'export-config without a file' 2 (InstallUtil @('export-config'))
Set-ItemProperty $SettingsKey 'Motd' 'changed'
CheckEqual 'import-config' 0 (InstallUtil @('import-config', $exported, '--passphrase-file', $passFile))
CheckEqual 'import restored Motd' "$ProductName %v" (RegValue $SettingsKey 'Motd')

$features = Join-Path $work 'features.xml'
Set-Content $features -Encoding ascii -Value @'
<pGinaConfiguration version="1">
  <key path="">
    <value name="UseSystemDefaultTls" type="string">True</value>
    <value name="OfflineLogon" type="string">True</value>
    <value name="AuditEvents" type="string">True</value>
    <value name="LogRotation" type="string">True</value>
    <value name="ServiceAutoRestart" type="string">True</value>
    <value name="ServiceAutoRestartDelaySeconds" type="dword">2</value>
  </key>
</pGinaConfiguration>
'@
CheckEqual 'import-config enables the features' 0 (InstallUtil @('import-config', $features))
Check 'automatic service restart configured' ((RecoveryActions) -match 'RESTART') (RecoveryActions)
Restart-Service pGina -ErrorAction Continue
Check 'service runs with the features enabled' (WaitFor { (Get-Service pGina).Status -eq 'Running' })
if ($log) {
    Check 'log: rotation enabled' (WaitFor { (Get-Content $log.FullName -Raw) -like '*Log rotation enabled*' } 20)
    Check 'log: modern TLS enabled' (WaitFor { (Get-Content $log.FullName -Raw) -like '*Modern TLS enabled*' } 20)
}
$oldPid = (Get-CimInstance Win32_Service -Filter "Name='pGina'").ProcessId
if ($oldPid) {
    Stop-Process -Id $oldPid -Force
    Check 'service restarted after a crash' (WaitFor {
        $s = Get-CimInstance Win32_Service -Filter "Name='pGina'"
        $s.State -eq 'Running' -and $s.ProcessId -ne $oldPid
    } 60)
}
CheckEqual 'import-config restores the defaults' 0 (InstallUtil @('import-config', $exported, '--passphrase-file', $passFile))
Check 'automatic service restart removed' ((RecoveryActions) -notmatch 'RESTART') (RecoveryActions)
Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue

# ---------------------------------------------------------------------------
Section 'Silent uninstall'
# keep the logs for the report (the uninstaller deletes them)
Remove-Item $LogCopy -Recurse -Force -ErrorAction SilentlyContinue
Copy-Item (Join-Path $InstallDir 'log') $LogCopy -Recurse -ErrorAction SilentlyContinue
$uninstaller = Join-Path $InstallDir 'pGina-Uninstall.exe'
# _?= makes the uninstaller run in place and wait (otherwise it copies itself and returns)
$p = Start-Process -FilePath $uninstaller -ArgumentList @('/S', "_?=$InstallDir") -Wait -PassThru
CheckEqual 'uninstaller exit code' 0 $p.ExitCode
Check 'service removed' (WaitFor { $null -eq (Get-Service pGina -ErrorAction SilentlyContinue) } 30)
Check 'System32 credential provider removed' (-not (Test-Path $cp64))
Check 'SysWOW64 credential provider removed' (-not (Test-Path $cp32))
Check 'credential provider unregistered (64 bit)' (-not (Test-Path $cpKey))
Check 'credential provider unregistered (32 bit)' (-not (Test-Path $cpKey32))
Check 'CLSID removed' (-not (Test-Path "Registry::HKEY_CLASSES_ROOT\CLSID\$CpGuid"))
Check 'settings removed' (-not (Test-Path $SettingsKey))
$left = @(Get-ChildItem $InstallDir -Recurse -File -ErrorAction SilentlyContinue | Where-Object { $_.Name -ne 'pGina-Uninstall.exe' })
Check 'program files removed' ($left.Count -eq 0) (($left | Select-Object -First 10 -ExpandProperty FullName) -join ', ')

# ---------------------------------------------------------------------------
Section 'Silent install with a configuration file'
$config = Join-Path $env:TEMP 'pgina-smoke-config.xml'
Set-Content $config -Encoding ascii -Value '<pGinaConfiguration version="1"><key path=""><value name="Motd" type="string">from the installer</value></key></pGinaConfiguration>'
$p = Start-Process -FilePath $Installer -ArgumentList @('/S', "/CONFIG=`"$config`"") -Wait -PassThru
CheckEqual 'installer exit code' 0 $p.ExitCode
Check 'service is running' (WaitFor { (Get-Service pGina).Status -eq 'Running' })
CheckEqual 'configuration applied' 'from the installer' (RegValue $SettingsKey 'Motd')
Check 'other defaults written' (WaitFor { $null -ne (RegValue $SettingsKey 'LastUsernameEnable') })
if ($script:Failures.Count -gt 0) {
    Get-ChildItem (Join-Path $InstallDir 'log') -Filter *.txt -ErrorAction SilentlyContinue |
        ForEach-Object { Copy-Item $_.FullName (Join-Path $LogCopy "second-$($_.Name)") -ErrorAction SilentlyContinue }
}
if (Test-Path $uninstaller) {
    $p = Start-Process -FilePath $uninstaller -ArgumentList @('/S', "_?=$InstallDir") -Wait -PassThru
    CheckEqual 'uninstaller exit code' 0 $p.ExitCode
    Check 'service removed' (WaitFor { $null -eq (Get-Service pGina -ErrorAction SilentlyContinue) } 30)
}
Remove-Item $config -ErrorAction SilentlyContinue

# ---------------------------------------------------------------------------
Write-Host ''
if ($script:Failures.Count -eq 0) {
    Write-Host "All $($script:Checks) checks passed."
    exit 0
}
ShowLogs
Write-Host ''
Write-Host "$($script:Failures.Count) of $($script:Checks) checks FAILED:"
$script:Failures | ForEach-Object { Write-Host "  $_" }
exit 1
