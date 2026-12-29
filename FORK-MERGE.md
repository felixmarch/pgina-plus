# Features merged from the pGina fork

This merge (released as **pGina Plus 1.0.0**) brings the features of the pGina fork by MutonUfoAI
(<https://github.com/MutonUfoAI/pgina>, <https://mutonufoai.github.io/pgina/>,
versions 3.9.9.x) into the original pGina (<https://github.com/pgina/pgina>, 3.2.4.1).

The fork split from the original in 2012 (3.1.6) and rewrote large parts of the
credential provider, the service and the plugin API. Some of those rewrites are
why the original is more stable and compatible in some setups, so this merge does
**not** replace the original code with the fork's code. The fork's features were
ported into the original code base under these rules:

* **The plugin API stays compatible.** Nothing was removed or changed, only added.
  A reflection check of `Abstractions.dll`, `pGina.Shared.dll` and `pGina.Core.dll`
  shows 0 of the original public types, members and enum values missing.
  Plugins built against the original SDK load unchanged.
* **Configuration stays compatible.** Settings stay in `HKLM\SOFTWARE\pGina3` (the
  fork moved them to `pGina3.fork`). Plugins are still loaded from `Plugins\Core`
  and `Plugins\Contrib`, with any DLL name (the fork only loaded
  `pGina.Plugin.*.dll`). Stored values such as the LDAP hash methods keep their
  numbers.
* **New behavior is opt-in.** Every feature that changes what happens at logon is
  disabled by default, so an upgraded installation behaves like the original
  until an administrator enables something.
* **The original installer (NSIS) and build (`pGinaBuild.msbuild.xml`) are kept.**

## Core (service, configuration, credential provider)

Settings are on the new **Advanced** tab of the pGina configuration.

| Feature | Setting (`HKLM\SOFTWARE\pGina3`) | Default |
|---|---|---|
| Show the last logged-on user name in the logon screen | `LastUsernameEnable` | off |
| Verify domain accounts (`DOMAIN\user`, `user@domain`, plain names on domain members) against Active Directory without running the plugins | `EnableDomainLogon` | off |
| With domain logon: do not check plain user names against the domain | `PreferLocalAuthentication` | off |
| Verify local accounts **not** created by pGina against the local SAM without running the plugins | `SkipPluginsForLocalAccounts` | off |
| Delay a system shutdown while plugins finish logoff work, for example pgSMB2 uploading a profile (Vista+; service restart required) | `PreshutdownTimeoutMinutes` | 0 (off) |
| E-mail notification of plugin/service errors (sent in the background) | `notify_email`, `notify_smtp`, `notify_user`, `notify_pass` (encrypted), `notify_ssl`, `notify_cred` | off while recipients/SMTP are empty |
| NTP servers for plugins (pgSMB2) | `ntpservers` | empty |

Also included:

* New optional plugin interface `IPluginLogoffRequestAddTime`. Plugins use it to say
  they still have logoff work running; the service rejects a new logon of that user
  in the meantime, and optionally delays the shutdown.
* Many Windows API helpers from the fork in `Abstractions` (`pInvokes`, `Security`,
  `User`, the new `Networking` class), plus additional `UserInformation` properties
  (`Email`, `LoginScript`, `usri4_*`, `pgSMB_*`, `script_*`, `SessionID`, ...).
* Empty passwords work in the credential provider, and a crash with empty
  change-password fields is fixed.
* A 64-bit pointer truncation in `GetInteractiveUserList` is fixed.
* The real Windows version (RtlGetVersion) is logged.
* The `encryptsetting` tool stores an encrypted value in the pGina or a plugin's
  settings, for example `encryptsetting SearchPW "secret" <plugin GUID>`.

## New plugins (`Plugins\Contrib`)

| Plugin | Purpose |
|---|---|
| Kerberos | Authenticate against a Kerberos realm (SSPI, native `authdll`) |
| MultiEmail | Authenticate against several POP3/IMAP servers |
| HttpAuth | Authenticate against an HTTP(S) endpoint |
| SSHAuth | Authenticate against an SSH server (native `SSHAuthNative`, see below) |
| scripting | Run scripts in the authentication, authorization, gateway, notification and change password stages |
| pgSMB2 (+ `proquota`, `ImagexEX`) | Roaming profiles stored as WIM images on an SMB share, with a profile quota |

The plugins were adapted to the original plugin API, and these bugs from the fork
were fixed:

* **Kerberos:** strings were marshalled as ANSI to a `wchar_t*` API, a null password
  crashed the service, and SSPI handles leaked on every logon.
* **HttpAuth:**
  * The JSON body was built without escaping.
  * The password change sent the new password as `old`.
  * The response cache was not thread-safe.
  * The documented "cannot login" response line was ignored.
  * A DNS TXT answer overrode the configured server URL and was saved to the registry.
    Now the order is: environment variable, then the configured URL, then DNS, then
    the default, and nothing is saved.
* **scripting:** the logoff wait is limited to 15 minutes, so a user can't be
  locked out forever.
* **pgSMB2 / scripting:** null-safe with the original `UserInformation`.
* **SSHAuth:** the fork's prebuilt OpenSSL 1.1.0c / libssh2 1.8.0 static libraries
  are **not** included, because that OpenSSL version is end-of-life with known
  vulnerabilities. Since pGina Plus 1.0.3, `SSHAuthNative` is built with libssh2
  1.11.1 and the cryptography of Windows (WinCNG, no OpenSSL) as part of the
  default build, see `Plugins\Contrib\SSHAuth\SSHAuthNative\README-BUILD.txt`.
  It also uses IPv6 addresses and all addresses of the host, and times out after
  30 seconds instead of blocking the logon. Without the native DLL, the plugin
  fails authentication with a clear error.

The 64-bit Kerberos DLL (`authdllx64.dll`) is built by the new `BuildNativePlugins`
target, which is part of `BuildAll`. For the 1.0.0 release all native projects were
retargeted from the VS 2013 toolset (v120) to the VS 2026 toolset (v145). They now
need the Visual C++ 2015-2026 runtime, which the installer installs, and Windows
XP/Vista are no longer supported.

## Enhancements of existing plugins

**LDAP**
* BouncyCastle is no longer needed. Its DLL was never committed, so the plugin did
  not build. Hashes are unchanged: MD4 is now a managed implementation verified
  with the RFC 1320 test vectors.
* New change-password methods: MD5/SMD5, SHA256/384/512 and their salted variants,
  LM hash, timestamps (Unix seconds, shadow days, NT ticks) and **Active Directory
  password change**.
* **Certificate host name check** (security fix): with "Validate Server Certificate"
  enabled, the certificate must have been issued for the LDAP host (SAN DNS/IP, CN,
  wildcard). It is enabled for new configurations. Existing configurations keep
  the old behavior until it is enabled on the plugin's new **Advanced** tab,
  because the check fails if the server is configured by an IP address or alias
  that is not in the certificate.
* **Attribute converter** (Advanced tab): copies LDAP attributes of the user into
  `UserInformation`, for example `mail` to `Email`, `profilePath` to `usri4_profile`,
  or script entries for the scripting plugin.

**LocalMachine**
* Accounts it creates are marked with the description `pGina created`. The scripting
  plugin, pgSMB2 and `SkipPluginsForLocalAccounts` rely on this marker. Accounts
  created by older versions are not marked.
* Sets the home directory, home drive and roaming profile path when a plugin
  provides them.
* Removes leftover `ProfileList` keys together with a deleted profile.
* Optional Notification stage: runs the user's `LoginScript`, sets the profile quota
  and reports temporary profiles by e-mail.

**EmailAuth:** the default protocol is POP3 instead of empty.

**Plugin loader:** native helper DLLs in plugin folders are skipped with an
informational log message instead of an error.

## Not ported, on purpose

These fork changes were left out because they change existing behavior in ways that
hurt stability or compatibility, or because they are internal to the fork's own design:

* **The rewrite of the logon flow in the service.** This covers tracking several
  users per session, not running the plugins again on unlock/UAC/RunAs (where the
  password is only checked against Windows), and session events through a hidden
  window instead of `OnSessionChange`. In the original, plugins run on unlock (so
  for example a changed LDAP password is synced) and session events come from the SCM.
* **The rewrite of the credential provider.** It used `BlockInput`, extra windows on
  the logon desktop, other CredUI handling and a password change at logon. Only the
  small fixes listed above were taken.
* Moving the settings to `HKLM\SOFTWARE\pGina3.fork`, loading only
  `pGina.Plugin.*.dll`, the Inno Setup installer, and changing the service
  dependencies to TermService/LanmanServer.
* The fork's LDAP authorization/gateway rule format, which is incompatible with
  existing configurations.
* The fork's API changes: `SessionChange(int, reason, props)`,
  `ChangePassword(SessionProperties, ...)`, removal of `LogonInformation`, and
  getters that return `""` instead of `null` for existing properties.
* UTF-16 log files, help buttons linking to the fork's web site, and tab order
  tweaks.
* The old pgSMB plugin, which the fork itself replaced with pgSMB2.

## Verification

Done on a machine with the .NET Framework 4 build tools only (no Visual Studio):

* All C# projects build: core, configuration, tools, and all original and new plugins.
* All 18 plugin types load against the merged core with every interface member
  implemented.
* Plugin binaries built from the unmodified original sources load against the
  merged core.
* The public API diff of the core assemblies (original against merged) shows 0
  missing items.
* Unit checks of the new LDAP hash methods (MD4/NT/LM/SHA/MD5 test vectors) and the
  certificate host name matching (SAN, IP, CN, wildcard, negative cases).

For the 1.0.0 release, everything was also built with Visual Studio 2026 (toolset
v145), including the C++ parts: credential provider and GINA for x64 and Win32,
and the Kerberos `authdll` for both platforms. They compile without errors, and the
DLLs export the expected entry points (`DllGetClassObject`, `auth_user`).

**Not verified:** nothing was tested on a real logon. The GitHub-hosted Windows
runner has no logon screen, so interactive logon, unlock and the password-change
tile still need a test VM. Test the logon, unlock, change password and the
plugins you use on a test machine before deploying.
