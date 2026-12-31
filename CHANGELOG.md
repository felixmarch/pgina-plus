pGina Plus 1.1.0 (unreleased)
---------------------------
 All new features are optional and disabled by default. Existing settings and
 plugins keep working (plugin API 3.2.4.1). See doc/core/security-maintenance.md.

 - Core: new "Security & Maintenance" tab in the configuration tool.
 - Core: modern TLS for all plugins. Windows chooses the TLS version (TLS 1.2,
   1.3) instead of the SSL 3.0 / TLS 1.0 default of .NET 4.0.
 - Core: offline logon with cached credentials while the authentication server
   is unreachable, with a configurable expiry (default 14 days). Supported by
   LDAP, MySQL, RADIUS, SSHAuth, HttpAuth, Kerberos, Email and MultiEmail;
   other plugins can opt in with IReportsServerAvailability.
 - Core: export and import of the configuration, with secrets protected by a
   passphrase. Available in the configuration tool, in pGina.InstallUtil.exe
   and as installer switches /CONFIG= and /CONFIGPASSFILE=.
 - Core: audit events for logons and password changes in the Windows
   Application event log (source pGinaAudit).
 - Core: size based rotation of the log files.
 - Core: automatic restart of the service after a crash.
 - Core: configuration check that reports risky or incomplete settings.
 - LocalMachine: protection of existing local accounts, a list of protected
   accounts, skipping the reset of unchanged passwords, and a cryptographic
   generator for scrambled passwords.
 - RADIUS: Message-Authenticator (protection against BlastRADIUS,
   CVE-2024-3596) and mapping of reply attributes to local groups.
 - LDAP: nested Active Directory groups, password change with RFC 3062,
   escaping of user names, clearer messages for Active Directory errors.
 - MySQL and MySQL Logger: current connector (MySqlConnector 2.6.2) for MySQL 8
   and later, with optional certificate verification. The revocation check can
   be skipped for private CAs, and the log explains why a connection failed.
 - MySQL: with the current connector, table names are quoted, so the default
   group table "groups" works on MySQL 8, where it is a reserved word.
 - MySQL: bcrypt and PBKDF2 password hashes.
 - MySQL Logger: open sessions can be marked with NULL instead of a zero date,
   which MySQL 5.7 and later reject by default.
 - Session Limit: configurable warnings before the logoff.
 - SSHAuth: opt-in host key verification (SHA256 fingerprint and/or OpenSSH
   known_hosts file), off by default.
 - SSHAuth: opt-in keyboard-interactive password prompts, and an option to
   disable the password method, and an option to send the password only once.
 - SSHAuth: opt-in UTF-8 user names and passwords. The default remains the
   Windows ANSI code page.
 - Tests/SSHAuthTest.ps1 covers the new SSHAuth options against the OpenSSH
   server of Windows.
 - Regression tests and the installer smoke test cover the new features.
 - Fixed: upgrading over a running pGina service left the files in use by the
   service at the old version, and a silent install still reported success.
   The installer now stops the service before it copies files (bug from
   pGina 3.x).
 - Fixed: the "Advanced" tab of the configuration tool was never shown (bug
   since pGina Plus 1.0.0).
 - Integration tests (Tests/IntegrationTests) run by the GitHub workflow: logons
   through the installed service, upgrade from 1.0.3, real MySQL, OpenLDAP,
   FreeRADIUS, OpenSSH and Samba AD servers, and a Windows session opened over
   Remote Desktop.
 - The GitHub tag build writes the release notes from CHANGELOG.md and the
   installer SHA-256.

pGina Plus 1.0.3 (2026/12/29)
---------------------------
 - SSHAuth: the native library (SSHAuthNative.dll, SSHAuthNativex64.dll) is now
   built and installed. It uses libssh2 1.11.1 with the cryptography of Windows
   (WinCNG), so no OpenSSL or zlib is needed; the build downloads the pinned
   libssh2 source and checks its SHA-256 (Plugins/Contrib/SSHAuth/SSHAuthNative/
   build-libssh2.ps1, /p:SkipSSHAuthNative=true to leave it out).
 - SSHAuth: IPv6 hosts and all addresses of a host name work (only an IPv4 socket
   was opened before, so e.g. "localhost" failed), each step times out after 30
   seconds, and libssh2 is cleaned up after every logon.
 - SSHAuth: a failed SSH key exchange (which happens occasionally, before the
   password is sent) is retried up to 3 times.
 - Tests/SSHAuthTest.ps1: the GitHub build tests SSHAuth (32 and 64 bit) against
   the OpenSSH server of Windows.

pGina Plus 1.0.2 (2026/12/05)
---------------------------
 - Regression tests run by the GitHub workflow after every build: plugin API
   compatibility (Tests/api-baseline.txt), plugin loading, LDAP hash methods and
   certificate host name check, versions (Tests/RegressionTests,
   msbuild pGinaBuild.msbuild.xml /t:Test), and an installer smoke test that
   installs, checks and uninstalls pGina Plus on the runner
   (Tests/InstallerSmokeTest.ps1).
 - Fixed: a silent install (setup.exe /S) had no installation directory, because
   the installer set it only when its window opened (bug from pGina 3.x).
   /D=<folder> now also works with the installer window.

pGina Plus 1.0.1 (2026/12/04)
---------------------------
 - The product name is now spelled "pGina Plus" everywhere (installer,
   version information, configuration tool, default logon message, docs).
 - The installer is built by GitHub Actions (.github/workflows/build.yml) on
   a GitHub-hosted Windows runner with Visual Studio 2026; pushing a tag
   v<version> attaches it to the release. See doc/development/README.md.
 - The repository moved to https://github.com/felixmarch/pgina-plus.
 No functional changes compared to 1.0.0.

pGina Plus 1.0.0 (2026/12/04)
---------------------------
 First release of pGina Plus: pGina 3.2.4.1 plus the features of the pGina
 fork 3.9.9.x. Drop-in replacement for pGina 3.x: same settings, same plugin
 API (assembly version 3.2.4.1). All new behavior is disabled by default.
 See FORK-MERGE.md and doc/ for details.
 - Renamed to pGina Plus, product version 1.0.0, installer
   pGinaPlus-1.0.0-setup.exe. Documentation in doc/ (Markdown).
 - Built with Visual Studio 2026 (C++ toolset v145 instead of VS 2013 v120).
   The native parts need the Visual C++ 2015-2026 runtime, which the installer
   now installs by default (x86 and x64). Windows XP/Vista and the GINA are no
   longer supported.
 - Core: optional domain logon / local account logon without plugins,
   last user name in the logon screen, e-mail error notification,
   shutdown delay for plugin logoff work (IPluginLogoffRequestAddTime),
   empty password support, "Advanced" configuration tab, encryptsetting tool.
 - New plugins: Kerberos, MultiEmail, HttpAuth, SSHAuth, scripting, pgSMB2.
 - LDAP: no BouncyCastle dependency, more hash methods, AD password change,
   certificate host name verification, attribute converter.
 - LocalMachine: home directory / roaming profile from plugins, ProfileList
   cleanup, optional logon script and profile quota.
 - Fixes: 64 bit pointer truncation in GetInteractiveUserList, NULL
   dereference in the change password scenario.

3.2.4.1-beta (2014/09/26)
---------------------------
 - Single user plugin denys logon when single user account already
   has active session.

3.2.4.0-beta (2014/06/30)
---------------------------
 - Fix issue with fields not appearing when service status is hidden.  (#231)
   
3.2.3.0-beta (2014/06/20)
---------------------------
 - LDAP plugin feature: option to use authentication bind when searching 
   in authorization and gateway stages. (#224)
 - MySQL plugin: add option to prevent (or not) logon in gateway if 
   server error occurs.  (#213)

3.2.2.0 BETA (2014/06/17)
---------------------------
 - Bug fix for credential provider not properly revealing the un/password
   fields on Windows 7 when the service becomes available. (#231)
 - Add support for Start TLS in LDAP plugin.  (#214)
 - Update installer to the more modern UI.

3.2.1.0 BETA (2014/06/05)
---------------------------
 - New plugin: DriveMapper, maps drives after logon.
 - Added option for hiding username/password fields (#219)
 - Username/password fields are hidden when service is not available.
 - Removed option to hide MOTD.  Users can just leave text blank if desired.
 - Fix null pointer issues with blank username/passwords (#220)
 - Fix issue with non GUID entries in CP list (#210)
 - Lots of updates to the RADIUS plugin (Oooska, #223)
 - Bug fix with unlock scenario not processing plugins (#227)
 - New installer based on NullSoft NSIS.

3.2.0.0 BETA (2013/10/17)
---------------------------
 - Support for changing passwords (#26)
 - Change password plugin support: LDAP and LocalMachine
 - Accepts credentials from RDP clients (#208) (weiss)
 - RADIUS plugin: support for multiple servers (#205) (weiss)
 - LDAP plugin: support for dereferencing
 - Switch to IDictionary in RPC 

3.1.8.0 (2013/06/03)
---------------------------
 - First stable release for 3.1
 - Re-add support for the CredUI scenario.  (#195)
 - Option to make pGina the default tile. (#182)
 - Service is now dependent on RPC, improves startup time.
 - Improve resize behavior of configuration. (#188)
 - Various bug fixes (#146, #187, #177)

3.1.7.0 BETA (2013/01/07)
---------------------------
 - Configurable login progress message while plugins are executing.
 - Plugins split into "Core" and "Contrib" directories. 
 - New icon
 - New tile image (Win 8 style)
 - Remove support for the CredUI scenario.
 - Installer now installs the VS2012 redistributable package.
 - MySQL plugin support for group-based authorization.

3.1.6.0 BETA (2012/10/24)
---------------------------
 - Support for filtering in CredUI scenario.
 - Simulator explains lack of logging when using pGina service.
 - Support for using original username in the unlock scenario (CP only, #154).
 - Fix session cache bug related to CredUI login (#153).

3.1.5.0 BETA (2012/10/03)
---------------------------
 - Filtering of any credential provider (#144, #132)
 - MySQL:  Fix for problem when no hash alg is used (#145)
 - Email Auth:  IMAP fixes (#150. #151)

3.1.4.0 BETA (2012/07/26)
---------------------------
 - MySQL Auth Plugin: support for groups in Gateway (#114)
 - Show group list in simulator.
 - Support AutoAdminLogon in GINA (#99)
 - Fixes for dependency loading (#142,#143)

3.1.3.0 BETA (2012/07/12)
---------------------------
 - RADIUS plugin: Improved logging and thread safety (Oooska)
 - Fix: crash when unresolvable SIDs exist in groups (#121)
 - LocalMachine plugin: make options more flexible for password scrambling
   and profile deletion.

3.1.2.0 BETA (2012/07/02)
---------------------------
 - New RADIUS plugin (Oooksa)
 - Fix: install Cred Prov using env (#137)
 - Configuration UI tweaks

3.1.1.0 BETA (2012/06/23)
---------------------------
 - LocalMachine plugin: change functionality of the scramble passwords
   option.  (#136)
 - LDAP plugin: support groupOfUniqueNames and groupOfNames object
   classes.  (#135)
 - LDAP plugin: better tool-tips
 - GINA support for optional MOTD and service status.

3.1.0.0 BETA (2012/06/05)
---------------------------
 - Simulator reworked to include individual plugin information
 - MySQL Logger plugin numerous changes (Oooska)
 - Single User Login plugin provides more flexibility in options (Oooksa)
 - LDAP plugin includes support for group authorization and adding/removing
   from local groups.
 - Add IStatefulPlugin interface to plugin API
 - MySQL auth plugin includes configurable column names
 - Make MOTD and service status display optional (in Credential Providers)

3.0.12.1 (2012/06/05)
---------------------------
 - Fix for custom CA certs in Windows store (#107)
 - Icon improvements

3.0.12.0 (2012/05/29)
---------------------------
 - Installer enhancements: internal changes, less noisy at post install
 - Fix issue with web services (#127)
 - Fix issue with failure when network is disconnected (#128)
 - Change default setting for Local Machine authorization stage (#119)

3.0.11.2 (2012/05/16)
---------------------------
 - Add some additional logging in install mode.

3.0.11.1 (2012/05/08)
---------------------------
 - Bug fix for systems with password security policies (#126)

3.0.11.0 (2012/04/07)
---------------------------
 - LDAP plugin option to always fail on empty passwords (#118)

3.0.10.0 (2012/03/25)
---------------------------
 - EmailAuth Plugin updates to 3.0.0.1
 - Add UsernameMod plugin by Evan Horne

3.0.9.0 BETA (2012/03/10)
----------------------------
 - Added EmailAuth plugin by Evan Horne
 - Fixed Issue #93 - GINA crashes if left at login window for several minutes
 - Fixed Bug with SingleUser plugin password
 - Fixed Issue #98 - Trim whitespace around username prior to login

3.0.8.0 BETA (2012/02/13)
----------------------------
 - Added install utility to manage all post install/uninstall tasks.
 - Install utility sets ACLs on registry key to only allow SYSTEM/Admin access.
 - Log files moved to separate directory (default).
 - Service spawns thread to handle initialization so that service can
   respond immediately to the OS on startup.
 - Fix configuration bug in LDAP Auth plugin (issue #95)

3.0.7.0 BETA (2012/01/25)
----------------------------
 - MySQL Auth plugin support for salted hashes and base 64 encoding.
 - Configuration app now requires admin escalation in order to run.

3.0.6.0 BETA (2012/01/10)
----------------------------
 - Improved exception handling in user cleanup.
 - Fix bug in locked scenario (#80)
 - Better "login failed" messages from LDAP auth plugin.

3.0.5.0 BETA (2012/01/03)
----------------------------
 - Minor logging changes.

3.0.4.0 BETA (2012/01/02)
----------------------------
 - Error handling fixes (#79)

3.0.3.0 BETA (2012/01/02)
----------------------------
 - Config UI improvments.
 - Installer fixes
 - Improve external DLL loading (#71).
 - Major speed improvements in LocalMachine plugin.
 - Fix GINA on XP.


3.0.2.0-BETA (2011/11/05)
----------------------------
 - Add msbuild file.
 - Add MySQL auth plugin.

3.0.1.0 BETA (2011/10/15)
----------------------------
 - Initial release.

