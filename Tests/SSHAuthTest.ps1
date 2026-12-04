<#
.SYNOPSIS
  SSHAuth plugin test against a real SSH server (the OpenSSH server of Windows).

.DESCRIPTION
  STARTS THE OpenSSH SERVER (sshd) AND CREATES A TEMPORARY LOCAL USER ON THIS
  COMPUTER, so it runs only on the GitHub Actions runner (a fresh virtual machine
  for every run) or, with -Force, on a disposable test VM.

  Calls the plugin's ssh_connect_and_pw_auth (pGina.Plugin.SSHAuth.dll from the
  build output, which loads SSHAuthNative.dll / SSHAuthNativex64.dll next to it)
  in a 64 bit and a 32 bit PowerShell and checks:
    * the correct password is accepted (IPv4, IPv6 and "localhost")
    * a wrong password and an unknown user are rejected
    * a closed port and an unknown host fail with the right error

  Windows PowerShell 5.1 (powershell.exe), run as administrator.
#>
param(
    [string]$PluginDir,
    [switch]$Force
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2

$InGitHub = $env:GITHUB_ACTIONS -eq 'true'
if (-not $InGitHub -and -not $Force) {
    throw 'This test starts sshd and creates a local user on this computer. Run it only on a disposable VM, with -Force.'
}
$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Run as administrator.' }

$Root = Split-Path -Parent $PSScriptRoot
if (-not $PluginDir) { $PluginDir = Join-Path $Root 'Plugins\Contrib\bin' }
$PluginDir = (Resolve-Path $PluginDir).Path

$script:Failures = New-Object System.Collections.Generic.List[string]
$script:Checks = 0

function Check([string]$Name, [bool]$Ok, [string]$Detail = '') {
    $script:Checks++
    if ($Ok) { Write-Host "  ok    $Name"; return }
    $text = if ($Detail) { "${Name}: $Detail" } else { $Name }
    $script:Failures.Add($text)
    Write-Host "  FAIL  $text"
    if ($InGitHub) { Write-Host "::error title=SSHAuth test::$text" }
}

# ---------------------------------------------------------------------------
Write-Host '== SSH server'
$sshd = Get-Service sshd -ErrorAction SilentlyContinue
if (-not $sshd) {
    Write-Host '        installing the OpenSSH server capability'
    Add-WindowsCapability -Online -Name 'OpenSSH.Server~~~~0.0.1.0' | Out-Null
}
Start-Service sshd
$deadline = (Get-Date).AddSeconds(30)
while (-not (Get-NetTCPConnection -LocalPort 22 -State Listen -ErrorAction SilentlyContinue) -and (Get-Date) -lt $deadline) { Start-Sleep 1 }
Check 'sshd listens on port 22' ($null -ne (Get-NetTCPConnection -LocalPort 22 -State Listen -ErrorAction SilentlyContinue))
$sshdExe = (Get-CimInstance Win32_Service -Filter "Name='sshd'").PathName.Trim('"')
Write-Host "        $((Get-Item $sshdExe).VersionInfo.ProductVersion) ($sshdExe)"

# temporary local user with a random password (letters, digits and symbols)
$User = 'pgina-ssh-test'
$chars = 'abcdefghijkmnopqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789!#%+-_'.ToCharArray()
$rng = New-Object Security.Cryptography.RNGCryptoServiceProvider
$bytes = New-Object byte[] 24
$rng.GetBytes($bytes)
$Password = 'Aa1!' + (-join ($bytes | ForEach-Object { $chars[$_ % $chars.Length] }))
if (Get-LocalUser -Name $User -ErrorAction SilentlyContinue) { Remove-LocalUser -Name $User }
New-LocalUser -Name $User -Password (ConvertTo-SecureString $Password -AsPlainText -Force) -PasswordNeverExpires -Description 'pGina SSHAuth test' | Out-Null
Write-Host "        local user $User created"
# The sshd_config of Windows Server 2025 has "AllowGroups administrators "openssh users""
if (Get-LocalGroup -Name 'OpenSSH Users' -ErrorAction SilentlyContinue) {
    Add-LocalGroupMember -Group 'OpenSSH Users' -Member $User
    Write-Host "        $User added to the group OpenSSH Users"
}

# ---------------------------------------------------------------------------
# The calls run in separate 64 and 32 bit Windows PowerShell processes; the
# plugin selects SSHAuthNativex64.dll or SSHAuthNative.dll by its bitness.
$caller = @'
param([string]$PluginDir, [string]$CasesFile)
$ErrorActionPreference = 'Stop'
$t = [Reflection.Assembly]::LoadFrom((Join-Path $PluginDir 'pGina.Plugin.SSHAuth.dll')).GetType('pGina.Plugin.SSHAuth.PluginImpl', $true)
$m = $t.GetMethod('ssh_connect_and_pw_auth')
foreach ($c in (Get-Content $CasesFile -Raw | ConvertFrom-Json)) {
    $sb = [System.Text.StringBuilder]::new(1024)
    $p = [object[]]::new(6)
    $p[0] = $c.Host; $p[1] = $c.Port; $p[2] = $c.User; $p[3] = $c.Password; $p[4] = $sb; $p[5] = 1024
    $rc = $m.Invoke($null, $p)
    [pscustomobject]@{ Name = $c.Name; Rc = $rc; Message = $sb.ToString() } | ConvertTo-Json -Compress
}
'@

$cases = @(
    @{ Name = 'correct password (127.0.0.1)'; Host = '127.0.0.1'; Port = '22'; User = $User; Password = $Password; Expect = 'ok' }
    @{ Name = 'correct password (::1, IPv6)'; Host = '::1'; Port = '22'; User = $User; Password = $Password; Expect = 'ok' }
    @{ Name = 'correct password (localhost)'; Host = 'localhost'; Port = '22'; User = $User; Password = $Password; Expect = 'ok' }
    @{ Name = 'wrong password'; Host = '127.0.0.1'; Port = '22'; User = $User; Password = 'wrong-password'; Expect = 'authfail' }
    @{ Name = 'unknown user'; Host = '127.0.0.1'; Port = '22'; User = 'no-such-user-pgina'; Password = $Password; Expect = 'authfail' }
    @{ Name = 'closed port'; Host = '127.0.0.1'; Port = '1'; User = $User; Password = $Password; Expect = 'rc4' }
    @{ Name = 'unknown host'; Host = 'no-such-host.invalid'; Port = '22'; User = $User; Password = $Password; Expect = 'rc2' }
)
# Repeated logons: a sporadic key exchange failure must be retried by the DLL
$cases += 1..20 | ForEach-Object { @{ Name = "repeated logon $_"; Host = '127.0.0.1'; Port = '22'; User = $User; Password = $Password; Expect = 'ok' } }

$tmp = Join-Path $env:TEMP ('pgina-sshauth-' + [guid]::NewGuid())
New-Item -ItemType Directory $tmp | Out-Null
try {
    $callerFile = Join-Path $tmp 'caller.ps1'
    $casesFile = Join-Path $tmp 'cases.json'
    Set-Content $callerFile $caller -Encoding UTF8
    $cases | ConvertTo-Json | Set-Content $casesFile -Encoding UTF8

    foreach ($ps in @(@{ Bits = 64; Exe = "$env:windir\System32\WindowsPowerShell\v1.0\powershell.exe" },
                      @{ Bits = 32; Exe = "$env:windir\SysWOW64\WindowsPowerShell\v1.0\powershell.exe" })) {
        Write-Host ''
        Write-Host "== SSHAuth plugin, $($ps.Bits) bit ($(if ($ps.Bits -eq 64) { 'SSHAuthNativex64.dll' } else { 'SSHAuthNative.dll' }))"
        $output = & $ps.Exe -NoProfile -ExecutionPolicy Bypass -File $callerFile -PluginDir $PluginDir -CasesFile $casesFile 2>&1
        $results = @{}
        foreach ($line in $output) {
            $text = "$line"
            if ($text.StartsWith('{')) { $r = $text | ConvertFrom-Json; $results[$r.Name] = $r }
            else { Write-Host "        $text" }
        }
        foreach ($c in $cases) {
            $r = $results[$c.Name]
            if (-not $r) { Check $c.Name $false 'no result (the call failed)'; continue }
            $detail = "rc=$($r.Rc) $($r.Message)"
            switch ($c.Expect) {
                'ok'       { Check $c.Name ($r.Rc -eq 0) $detail }
                'authfail' { Check $c.Name ($r.Rc -lt 0 -and $r.Message -like '*authentication failed*') $detail }
                'rc4'      { Check $c.Name ($r.Rc -eq 4) $detail }
                'rc2'      { Check $c.Name ($r.Rc -eq 2) $detail }
            }
            if ($r.Rc -ne 0) { Write-Host "        $($c.Name): $detail" }
        }
    }
}
finally {
    Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
    Remove-LocalUser -Name $User -ErrorAction SilentlyContinue
    Stop-Service sshd -ErrorAction SilentlyContinue
}

Write-Host ''
if ($script:Failures.Count -eq 0) {
    Write-Host "All $($script:Checks) checks passed."
    exit 0
}
Write-Host "$($script:Failures.Count) of $($script:Checks) checks FAILED:"
$script:Failures | ForEach-Object { Write-Host "  $_" }
# sshd log for diagnosis
Get-WinEvent -LogName 'OpenSSH/Operational' -MaxEvents 30 -ErrorAction SilentlyContinue |
    ForEach-Object { Write-Host "  sshd: $($_.TimeCreated.ToString('HH:mm:ss')) $($_.Message)" }
exit 1
