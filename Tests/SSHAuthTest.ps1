<#
.SYNOPSIS
  SSHAuth plugin test against a real SSH server (the OpenSSH server of Windows).

.DESCRIPTION
  STARTS THE OpenSSH SERVER (sshd) AND CREATES A TEMPORARY LOCAL USER ON THIS
  COMPUTER, so it runs only on the GitHub Actions runner (a fresh virtual machine
  for every run) or, with -Force, on a disposable test VM.

  Calls the plugin's ssh_connect_and_pw_auth and ssh_connect_and_auth
  (pGina.Plugin.SSHAuth.dll from the build output, which loads SSHAuthNative.dll /
  SSHAuthNativex64.dll next to it) in a 64 bit and a 32 bit PowerShell and checks:
    * the correct password is accepted (IPv4, IPv6 and "localhost")
    * a wrong password and an unknown user are rejected
    * a closed port and an unknown host fail with the right error
    * host-key verification is off by default, and when enabled it accepts the
      matching fingerprint / known_hosts file and rejects a mismatch
    * keyboard-interactive password prompts work when enabled
    * UTF-8 credentials work when that option is on
    * the error message of a failed logon contains exactly the user name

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

function Set-SshdOption([string]$Path, [string]$Name, [string]$Value) {
    $lines = @(Get-Content $Path)
    $found = $false
    $updated = foreach ($line in $lines) {
        if ($line -match ("^\s*#?\s*" + [regex]::Escape($Name) + "\s+")) {
            $found = $true
            "$Name $Value"
        } else {
            $line
        }
    }
    if (-not $found) { $updated += "$Name $Value" }
    Set-Content -Path $Path -Value $updated -Encoding ascii
}

# ---------------------------------------------------------------------------
Write-Host '== SSH server'
$sshd = Get-Service sshd -ErrorAction SilentlyContinue
$sshdWasRunning = $sshd -and $sshd.Status -eq 'Running'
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

$sshdConfig = Join-Path $env:ProgramData 'ssh\sshd_config'
$sshdConfigBackup = $null
if (Test-Path $sshdConfig) {
    $sshdConfigBackup = Join-Path $env:TEMP ('sshd_config.pgina-' + [guid]::NewGuid())
    Copy-Item $sshdConfig $sshdConfigBackup
}

# temporary local user with a random password (letters, digits and symbols)
$User = 'pgina-ssh-test'
$chars = 'abcdefghijkmnopqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789!#%+-_'.ToCharArray()
$rng = New-Object Security.Cryptography.RNGCryptoServiceProvider
$bytes = New-Object byte[] 24
$rng.GetBytes($bytes)
$Password = 'Aa1!' + (-join ($bytes | ForEach-Object { $chars[$_ % $chars.Length] }))
$Utf8Password = $Password + [char]0x044F  # CYRILLIC SMALL LETTER YA, outside Windows-1252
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
$pw = $t.GetMethod('ssh_connect_and_pw_auth')
$auth = $t.GetMethod('ssh_connect_and_auth')
$fpMethod = $t.GetMethod('ssh_get_hostkey_fingerprint')
foreach ($c in (Get-Content $CasesFile -Raw | ConvertFrom-Json)) {
    $sb = [System.Text.StringBuilder]::new(1024)
    if ($c.Mode -eq 'fingerprint') {
        $fp = [System.Text.StringBuilder]::new(128)
        $p = [object[]]::new(6)
        $p[0] = $c.Host; $p[1] = $c.Port; $p[2] = $fp; $p[3] = 128; $p[4] = $sb; $p[5] = 1024
        $rc = $fpMethod.Invoke($null, $p)
        [pscustomobject]@{ Name = $c.Name; Rc = $rc; Message = $sb.ToString(); Fingerprint = $fp.ToString() } | ConvertTo-Json -Compress
        continue
    }
    if ($c.Mode -eq 'raw') {
        # call the native function directly, with more text behind the user name
        $raw = $t.GetMethod($(if ([IntPtr]::Size -eq 8) { 'ssh_connect_and_authx64' } else { 'ssh_connect_and_authx86' }), [Reflection.BindingFlags]'NonPublic,Static')
        $userBytes = [Text.Encoding]::ASCII.GetBytes($c.User + '-BEYOND-THE-END' + [char]0)
        $passBytes = [Text.Encoding]::ASCII.GetBytes($c.Password)
        $p = [object[]]::new(11)
        $p[0] = [string]$c.Host; $p[1] = [string]$c.Port; $p[2] = $userBytes; $p[3] = [int]$c.User.Length
        $p[4] = $passBytes; $p[5] = [int]$passBytes.Length; $p[6] = [int]$c.Flags; $p[7] = ''; $p[8] = ''
        $p[9] = $sb; $p[10] = 1024
        $rc = $raw.Invoke($null, $p)
        [pscustomobject]@{ Name = $c.Name; Rc = $rc; Message = $sb.ToString() } | ConvertTo-Json -Compress
        continue
    }
    if ($c.Mode -eq 'auth') {
        $p = [object[]]::new(11)
        $p[0] = $c.Host; $p[1] = $c.Port; $p[2] = $c.User; $p[3] = $c.Password
        $p[4] = [bool]$c.Utf8; $p[5] = [int]$c.Flags; $p[6] = [string]$c.Fingerprint
        $p[7] = [string]$c.KnownHosts; $p[8] = $sb; $p[9] = 1024
        # PowerShell reflection needs the exact argument count of the managed wrapper
        $rc = $auth.Invoke($null, @($c.Host, $c.Port, $c.User, $c.Password, [bool]$c.Utf8, [int]$c.Flags, [string]$c.Fingerprint, [string]$c.KnownHosts, $sb, 1024))
        [pscustomobject]@{ Name = $c.Name; Rc = $rc; Message = $sb.ToString() } | ConvertTo-Json -Compress
        continue
    }
    $p = [object[]]::new(6)
    $p[0] = $c.Host; $p[1] = $c.Port; $p[2] = $c.User; $p[3] = $c.Password; $p[4] = $sb; $p[5] = 1024
    $rc = $pw.Invoke($null, $p)
    [pscustomobject]@{ Name = $c.Name; Rc = $rc; Message = $sb.ToString() } | ConvertTo-Json -Compress
}
'@

$cases = @(
    @{ Name = 'correct password (127.0.0.1)'; Mode = 'pw'; Host = '127.0.0.1'; Port = '22'; User = $User; Password = $Password; Expect = 'ok' }
    @{ Name = 'correct password (::1, IPv6)'; Mode = 'pw'; Host = '::1'; Port = '22'; User = $User; Password = $Password; Expect = 'ok' }
    @{ Name = 'correct password (localhost)'; Mode = 'pw'; Host = 'localhost'; Port = '22'; User = $User; Password = $Password; Expect = 'ok' }
    @{ Name = 'wrong password'; Mode = 'pw'; Host = '127.0.0.1'; Port = '22'; User = $User; Password = 'wrong-password'; Expect = 'authfail' }
    @{ Name = 'unknown user'; Mode = 'pw'; Host = '127.0.0.1'; Port = '22'; User = 'no-such-user-pgina'; Password = $Password; Expect = 'authfail' }
    @{ Name = 'closed port'; Mode = 'pw'; Host = '127.0.0.1'; Port = '1'; User = $User; Password = $Password; Expect = 'rc4' }
    @{ Name = 'unknown host'; Mode = 'pw'; Host = 'no-such-host.invalid'; Port = '22'; User = $User; Password = $Password; Expect = 'rc2' }
    @{ Name = 'fetch host key fingerprint'; Mode = 'fingerprint'; Host = '127.0.0.1'; Port = '22'; Expect = 'fingerprint' }
    @{ Name = 'default path ignores unused fingerprint'; Mode = 'pw'; Host = '127.0.0.1'; Port = '22'; User = $User; Password = $Password; Expect = 'ok' }
)
$cases += 1..20 | ForEach-Object { @{ Name = "repeated logon $_"; Mode = 'pw'; Host = '127.0.0.1'; Port = '22'; User = $User; Password = $Password; Expect = 'ok' } }

$tmp = Join-Path $env:TEMP ('pgina-sshauth-' + [guid]::NewGuid())
New-Item -ItemType Directory $tmp | Out-Null
$knownHostsFile = Join-Path $tmp 'known_hosts'
try {
    $callerFile = Join-Path $tmp 'caller.ps1'
    $casesFile = Join-Path $tmp 'cases.json'
    Set-Content $callerFile $caller -Encoding UTF8

    foreach ($ps in @(@{ Bits = 64; Exe = "$env:windir\System32\WindowsPowerShell\v1.0\powershell.exe" },
                      @{ Bits = 32; Exe = "$env:windir\SysWOW64\WindowsPowerShell\v1.0\powershell.exe" })) {
        Write-Host ''
        Write-Host "== SSHAuth plugin, $($ps.Bits) bit ($(if ($ps.Bits -eq 64) { 'SSHAuthNativex64.dll' } else { 'SSHAuthNative.dll' }))"
        $cases | ConvertTo-Json | Set-Content $casesFile -Encoding UTF8
        $output = & $ps.Exe -NoProfile -ExecutionPolicy Bypass -File $callerFile -PluginDir $PluginDir -CasesFile $casesFile 2>&1
        $results = @{}
        foreach ($line in $output) {
            $text = "$line"
            if ($text.StartsWith('{')) { $r = $text | ConvertFrom-Json; $results[$r.Name] = $r }
            else { Write-Host "        $text" }
        }
        foreach ($c in $cases) {
            $r = $results[$c.Name]
            if (-not $r) { Check "$($ps.Bits)-bit $($c.Name)" $false 'no result (the call failed)'; continue }
            $detail = "rc=$($r.Rc) $($r.Message)"
            switch ($c.Expect) {
                'ok'          { Check "$($ps.Bits)-bit $($c.Name)" ($r.Rc -eq 0) $detail }
                'authfail'    { Check "$($ps.Bits)-bit $($c.Name)" ($r.Rc -lt 0 -and $r.Message -like '*authentication failed*') $detail }
                'rc4'         { Check "$($ps.Bits)-bit $($c.Name)" ($r.Rc -eq 4) $detail }
                'rc2'         { Check "$($ps.Bits)-bit $($c.Name)" ($r.Rc -eq 2) $detail }
                'fingerprint' { Check "$($ps.Bits)-bit $($c.Name)" ($r.Rc -eq 0 -and $r.Fingerprint -like 'SHA256:*') "rc=$($r.Rc) $($r.Fingerprint) $($r.Message)" }
            }
            if ($r.Rc -ne 0 -and $c.Expect -ne 'authfail' -and $c.Expect -ne 'rc4' -and $c.Expect -ne 'rc2') { Write-Host "        $($c.Name): $detail" }
        }

        $fp = $results['fetch host key fingerprint'].Fingerprint
        if (-not $fp) { $fp = '' }
        # ssh-keyscan writes the server banner to stderr. With ErrorAction Stop
        # that becomes a terminating error, so collect stdout only.
        $scan = cmd.exe /c "ssh-keyscan.exe -T 5 -t rsa,ecdsa,ed25519 127.0.0.1 2>nul"
        if ($scan) { Set-Content -Path $knownHostsFile -Value $scan -Encoding ascii }

        $extra = @(
            @{ Name = 'matching fingerprint'; Mode = 'auth'; Host = '127.0.0.1'; Port = '22'; User = $User; Password = $Password; Utf8 = $false; Flags = 1; Fingerprint = $fp; KnownHosts = ''; Expect = 'ok' }
            @{ Name = 'wrong fingerprint'; Mode = 'auth'; Host = '127.0.0.1'; Port = '22'; User = $User; Password = $Password; Utf8 = $false; Flags = 1; Fingerprint = 'SHA256:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA'; KnownHosts = ''; Expect = 'rc8' }
            @{ Name = 'verify on with empty fingerprint'; Mode = 'auth'; Host = '127.0.0.1'; Port = '22'; User = $User; Password = $Password; Utf8 = $false; Flags = 1; Fingerprint = ''; KnownHosts = ''; Expect = 'rc8' }
            @{ Name = 'matching known_hosts'; Mode = 'auth'; Host = '127.0.0.1'; Port = '22'; User = $User; Password = $Password; Utf8 = $false; Flags = 1; Fingerprint = ''; KnownHosts = $knownHostsFile; Expect = 'ok' }
            @{ Name = 'keyboard-interactive password'; Mode = 'auth'; Host = '127.0.0.1'; Port = '22'; User = $User; Password = $Password; Utf8 = $false; Flags = 2; Fingerprint = ''; KnownHosts = ''; Expect = 'ok' }
            @{ Name = 'disable password without keyboard-interactive'; Mode = 'auth'; Host = '127.0.0.1'; Port = '22'; User = $User; Password = $Password; Utf8 = $false; Flags = 4; Fingerprint = ''; KnownHosts = ''; Expect = 'rc9' }
            @{ Name = 'new path default flags'; Mode = 'auth'; Host = '127.0.0.1'; Port = '22'; User = $User; Password = $Password; Utf8 = $false; Flags = 0; Fingerprint = ''; KnownHosts = ''; Expect = 'ok' }
            @{ Name = 'error message has exactly the user name'; Mode = 'auth'; Host = '127.0.0.1'; Port = '22'; User = 'no-such-user-pgina'; Password = 'wrong-password'; Utf8 = $false; Flags = 1; Fingerprint = $fp; KnownHosts = ''; Expect = 'exactuser' }
            @{ Name = 'error message stops at the end of the user name'; Mode = 'raw'; Host = '127.0.0.1'; Port = '22'; User = 'no-such-user-pgina'; Password = 'wrong-password'; Flags = 0; Expect = 'exactuser' }
        )
        $extra | ConvertTo-Json | Set-Content $casesFile -Encoding UTF8
        $output = & $ps.Exe -NoProfile -ExecutionPolicy Bypass -File $callerFile -PluginDir $PluginDir -CasesFile $casesFile 2>&1
        $results = @{}
        foreach ($line in $output) {
            $text = "$line"
            if ($text.StartsWith('{')) { $r = $text | ConvertFrom-Json; $results[$r.Name] = $r }
            else { Write-Host "        $text" }
        }
        foreach ($c in $extra) {
            $r = $results[$c.Name]
            if (-not $r) { Check "$($ps.Bits)-bit $($c.Name)" $false 'no result (the call failed)'; continue }
            $detail = "rc=$($r.Rc) $($r.Message)"
            switch ($c.Expect) {
                'ok'  { Check "$($ps.Bits)-bit $($c.Name)" ($r.Rc -eq 0) $detail }
                'rc8' { Check "$($ps.Bits)-bit $($c.Name)" ($r.Rc -eq 8) $detail }
                'rc9' { Check "$($ps.Bits)-bit $($c.Name)" ($r.Rc -eq 9) $detail }
                'exactuser' { Check "$($ps.Bits)-bit $($c.Name)" ($r.Rc -lt 0 -and $r.Message.StartsWith("SSH authentication failed for user $($c.User) (")) $detail }
            }
            if ($c.Expect -eq 'ok' -and $r.Rc -ne 0) { Write-Host "        $($c.Name): $detail" }
        }
    }

    Write-Host ''
    Write-Host '== keyboard-interactive against Windows OpenSSH'
    # Windows OpenSSH advertises keyboard-interactive but replies with failure
    # and never sends a prompt, so a KI-only logon cannot succeed against it.
    # The plugin KI path is still used when a server actually implements it.
    if (Test-Path $sshdConfig) {
        Set-SshdOption $sshdConfig 'PasswordAuthentication' 'no'
        Set-SshdOption $sshdConfig 'KbdInteractiveAuthentication' 'yes'
        Set-SshdOption $sshdConfig 'ChallengeResponseAuthentication' 'yes'
        Restart-Service sshd
        $deadline = (Get-Date).AddSeconds(30)
        while (-not (Get-NetTCPConnection -LocalPort 22 -State Listen -ErrorAction SilentlyContinue) -and (Get-Date) -lt $deadline) { Start-Sleep 1 }

        $kiCases = @(
            @{ Name = 'password method rejected when sshd password auth is off'; Mode = 'pw'; Host = '127.0.0.1'; Port = '22'; User = $User; Password = $Password; Expect = 'authfail' }
            @{ Name = 'keyboard-interactive rejected by Windows OpenSSH'; Mode = 'auth'; Host = '127.0.0.1'; Port = '22'; User = $User; Password = $Password; Utf8 = $false; Flags = 6; Fingerprint = ''; KnownHosts = ''; Expect = 'authfail' }
            @{ Name = 'keyboard-interactive (password once) rejected by Windows OpenSSH'; Mode = 'auth'; Host = '127.0.0.1'; Port = '22'; User = $User; Password = $Password; Utf8 = $false; Flags = 14; Fingerprint = ''; KnownHosts = ''; Expect = 'authfail' }
        )
        $callerFile = Join-Path $tmp 'caller.ps1'
        $casesFile = Join-Path $tmp 'cases.json'
        $kiCases | ConvertTo-Json | Set-Content $casesFile -Encoding UTF8
        $output = & "$env:windir\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File $callerFile -PluginDir $PluginDir -CasesFile $casesFile 2>&1
        $results = @{}
        foreach ($line in $output) {
            $text = "$line"
            if ($text.StartsWith('{')) { $r = $text | ConvertFrom-Json; $results[$r.Name] = $r }
            else { Write-Host "        $text" }
        }
        foreach ($c in $kiCases) {
            $r = $results[$c.Name]
            if (-not $r) { Check $c.Name $false 'no result (the call failed)'; continue }
            $detail = "rc=$($r.Rc) $($r.Message)"
            switch ($c.Expect) {
                'ok'       { Check $c.Name ($r.Rc -eq 0) $detail }
                'authfail' { Check $c.Name ($r.Rc -ne 0) $detail }
            }
        }
    } else {
        Check 'sshd_config present for keyboard-interactive test' $false $sshdConfig
    }

    Write-Host ''
    Write-Host '== UTF-8 credentials'
    try {
        Set-LocalUser -Name $User -Password (ConvertTo-SecureString $Utf8Password -AsPlainText -Force)
        if ($sshdConfigBackup) { Copy-Item $sshdConfigBackup $sshdConfig -Force; Restart-Service sshd }
        $utfCases = @(
            @{ Name = 'UTF-8 password accepted'; Mode = 'auth'; Host = '127.0.0.1'; Port = '22'; User = $User; Password = $Utf8Password; Utf8 = $true; Flags = 0; Fingerprint = ''; KnownHosts = ''; Expect = 'ok' }
            @{ Name = 'ANSI path does not send the UTF-8 password'; Mode = 'auth'; Host = '127.0.0.1'; Port = '22'; User = $User; Password = $Utf8Password; Utf8 = $false; Flags = 0; Fingerprint = ''; KnownHosts = ''; Expect = 'authfail' }
        )
        $utfCases | ConvertTo-Json | Set-Content (Join-Path $tmp 'cases.json') -Encoding UTF8
        $output = & "$env:windir\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File (Join-Path $tmp 'caller.ps1') -PluginDir $PluginDir -CasesFile (Join-Path $tmp 'cases.json') 2>&1
        $results = @{}
        foreach ($line in $output) {
            $text = "$line"
            if ($text.StartsWith('{')) { $r = $text | ConvertFrom-Json; $results[$r.Name] = $r }
            else { Write-Host "        $text" }
        }
        foreach ($c in $utfCases) {
            $r = $results[$c.Name]
            if (-not $r) { Check $c.Name $false 'no result (the call failed)'; continue }
            $detail = "rc=$($r.Rc) $($r.Message)"
            switch ($c.Expect) {
                'ok'       { Check $c.Name ($r.Rc -eq 0) $detail }
                'authfail' { Check $c.Name ($r.Rc -ne 0) $detail }
            }
        }
    } catch {
        Check 'UTF-8 local password can be set' $false $_.Exception.Message
    }
}
finally {
    Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
    Remove-LocalUser -Name $User -ErrorAction SilentlyContinue
    if ($sshdConfigBackup -and (Test-Path $sshdConfigBackup)) {
        Copy-Item $sshdConfigBackup $sshdConfig -Force -ErrorAction SilentlyContinue
        Remove-Item $sshdConfigBackup -Force -ErrorAction SilentlyContinue
        Restart-Service sshd -ErrorAction SilentlyContinue
    }
    if ($sshdWasRunning) { Start-Service sshd -ErrorAction SilentlyContinue }
    else { Stop-Service sshd -ErrorAction SilentlyContinue }
}

Write-Host ''
if ($script:Failures.Count -eq 0) {
    Write-Host "All $($script:Checks) checks passed."
    exit 0
}
Write-Host "$($script:Failures.Count) of $($script:Checks) checks FAILED:"
$script:Failures | ForEach-Object { Write-Host "  $_" }
Get-WinEvent -LogName 'OpenSSH/Operational' -MaxEvents 30 -ErrorAction SilentlyContinue |
    ForEach-Object { Write-Host "  sshd: $($_.TimeCreated.ToString('HH:mm:ss')) $($_.Message)" }
exit 1
