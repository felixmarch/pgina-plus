[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](../plugins/README.md) · [FAQ](../faq.md) · [Development](README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# Development: building pGina Plus

* Source: <https://github.com/felixmarch/pgina-plus>
* Writing your own plugin: [Writing a plugin](plugins.md)

## Requirements

* **Visual Studio 2026** (Community is fine) with the workloads *Desktop development
  with C++* (MSVC toolset **v145**, Windows 10/11 SDK) and *.NET desktop development*.
  pGina 3.x used Visual Studio 2013 (v120); the C++ projects were retargeted for
  pGina Plus 1.0.0.
* The .NET Framework 4.0 reference assemblies are optional. Visual Studio 2026 no
  longer installs them; then the build script compiles against the installed .NET
  Framework 4.x automatically. The assemblies still target .NET 4.0.
* For the installer: [NSIS 3](https://nsis.sourceforge.io/) (the installer or the
  portable zip; no extra plugins). The Visual C++ runtime installers are copied
  from Visual Studio (`VC\Redist\MSVC\v145`) by the build script.

## Repository layout

| Folder | Content |
|---|---|
| `pGina/src` | Core: `pGina-3.x.sln` with Abstractions, Shared, Core, Service, Configuration, credential provider (C++), GINA (C++), tools |
| `Plugins/Core`, `Plugins/Contrib` | Plugins, one solution each |
| `Plugins/Common` | Source shared by several plugins and linked into their projects: `OptionalSettings.cs` (optional settings and their dialog), `MySqlCompat.cs` (choice of MySQL connector) |
| `Plugins/lib/mysql-modern` | Prebuilt libraries for the optional MySQL features, installed to `lib\mysql` and loaded at runtime |
| `Plugins/SDK` | Reference assemblies for plugins (refreshed by every core build) |
| `Installer/nsis` | NSIS installer |
| `Tests` | Regression tests and the installer smoke test, see [Tests](#tests) |
| `doc` | This documentation |

## Build

From a *Developer Command Prompt for VS 2026* in the repository root:

```
msbuild pGinaBuild.msbuild.xml
```

or, to build everything and the installer:

```
msbuild pGinaBuild.msbuild.xml /t:Installer
```

| Target | Builds |
|---|---|
| `BuildAll` (default) | `BuildCore`, `BuildPlugins`, `BuildNativePlugins` |
| `BuildCore` | `pGina/src/pGina-3.x.sln` for x64 and Win32 → `pGina/src/bin` |
| `BuildPlugins` | every `Plugins/**/*.sln` (Any CPU; native parts 32 bit) → `Plugins/Core/bin`, `Plugins/Contrib/bin` |
| `BuildNativePlugins` | 64 bit native parts of plugins (Kerberos `authdllx64.dll`) |
| `BuildSSHAuthNative` | part of `BuildAll`: SSHAuth native DLLs (32 and 64 bit), after `BuildLibssh2` |
| `BuildLibssh2` | downloads the pinned libssh2 source once, checks its SHA-256 and builds it with the Windows crypto backend (no OpenSSL), see [SSHAuth](../plugins/sshauth.md#native-library) |
| `Installer` | `BuildAll`, copies `vc_redist.x86.exe`/`vc_redist.x64.exe` from Visual Studio and runs NSIS → `Installer\nsis\pGinaPlus-<version>-setup.exe` |
| `Test` | `BuildAll`, builds and runs the regression tests (`TestsinpGina.RegressionTests.exe`), see [Tests](#tests) |
| `Clean` | removes all outputs |

Options: `/p:MakeNsis=<path to makensis.exe>` (default `C:\Program Files (x86)\NSIS\makensis.exe`),
`/p:VCRedistDir=<folder with vc_redist.*.exe>`, `/p:Libssh2Zip=<libssh2-1.11.1.zip>`
(offline build, no download), `/p:SkipSSHAuthNative=true` (build without the SSHAuth
native DLLs and without libssh2).

The first build downloads the libssh2 source (1.3 MB, from the libssh2 GitHub
releases) and checks it against the SHA-256 pinned in
`Plugins/Contrib/SSHAuth/SSHAuthNative/build-libssh2.ps1`.

The installed native DLLs need the Visual C++ 2015-2026 runtime (the installer
installs it). Windows XP/Vista can't be targeted with the v145 toolset; the
installer refuses to run there.

## Building on GitHub

You don't need Visual Studio on your own computer: the workflow
[`.github/workflows/build.yml`](../../.github/workflows/build.yml) runs the same
build (`msbuild pGinaBuild.msbuild.xml /t:Installer`) on a GitHub-hosted
Windows Server 2025 runner with Visual Studio 2026. It downloads NSIS
(checked against its published SHA-1) and takes the Visual C++ runtime
installers from the runner's Visual Studio.

| Event | Result |
|---|---|
| Push to `master`, pull request | Installer as a workflow artifact |
| *Run workflow* button (Actions tab → *Build*) | Installer as a workflow artifact, for any branch |
| Push of a tag `v<version>` | Also attached to the GitHub release of the tag; if there is none yet, a **draft** release is created |

To get an installer from your own fork: fork the repository, enable Actions in
the fork (*Actions* tab), push your branch or click *Run workflow*, then download
the artifact `pGinaPlus-<version>-setup` from the run's summary page (it contains
the installer and its SHA-256). Artifacts are kept for 90 days by default.
Opening a pull request builds it as well, so reviewers can download and test the
installer of the pull request.

Making a release (maintainers):

1. Change the product version everywhere (see [Versions](#versions)) and add the
   changes to `CHANGELOG.md`.
2. Commit, then tag and push: `git tag v1.0.3` and `git push origin master v1.0.3`.
   The build fails if the tag doesn't match `VERSION` in `pGinaInstaller.nsi`.
3. When the workflow has finished, review the draft release on GitHub and
   publish it. The tag build fills the notes from the matching `CHANGELOG.md`
   section and the installer SHA-256. If the tag is rebuilt, the installer is
   replaced and the notes are updated with the new checksum.

The installers built by GitHub are not code-signed (neither are local builds).

## Versions

* **Product version** (`AssemblyInformationalVersion`, `AssemblyFileVersion`,
  `Installer/nsis/pGinaInstaller.nsi` `VERSION`, and the VERSIONINFO of
  `CredentialProvider.rc` and `Gina.rc`): 1.0.3. Change all of them for a release.
* **Assembly version** (`AssemblyVersion` in `pGina/src/Core/Properties/SharedAssemblyInfo.cs`):
  the plugin API version, 3.2.4.1. Change it only if the plugin API changes
  incompatibly.

## Compatibility rules

pGina Plus is a drop-in replacement for pGina 3.x. Please keep it that way:

* Only **add** to the public API of Abstractions, Shared and Core; never remove or
  change a signature.
* Keep the settings in `HKLM\SOFTWARE\pGina3`, and keep the service name, the
  credential provider GUID and the installation folder.
* New behavior that changes what happens at logon must be **opt-in** (off by default).
* Never change the stored numeric values of enums (for example LDAP hash methods);
  append new values.

The regression tests check the first and the last rule automatically, see [Tests](#tests).

Libraries that need a newer .NET Framework than 4.0 must not be referenced at
build time or placed in the plugin folders. Load them at runtime from a separate
folder, as `Plugins/Common/MySqlCompat.cs` does.

## Tests

The [GitHub workflow](#building-on-github) runs two kinds of tests after every
build; a failing test fails the pull request or the release.

**Regression tests** (`Tests/RegressionTests`, a console program without NuGet
packages). They only read the build output; they don't install anything or touch
the registry, so they are safe to run on your own computer:

```
msbuild pGinaBuild.msbuild.xml /t:Test
```

or, after a build, `Tests\bin\pGina.RegressionTests.exe`. They check:

| Area | Checks |
|---|---|
| Plugin API compatibility | The public API of `Abstractions`, `pGina.Shared` and `pGina.Core` (types, members, base types, interfaces, enum values) against [`Tests/api-baseline.txt`](../../Tests/api-baseline.txt), and the assembly version 3.2.4.1 |
| Plugins | Every plugin loads against the new core, implements all methods of its interfaces and still has the same stages; the Kerberos native DLLs have the right architecture |
| LDAP | The numbers of the password hash methods, every hash method (OpenSSL reference values, MD4 test suite of RFC 1320, salts, timestamps), the certificate host name check |
| Versions | The installer, the .NET assemblies, the credential provider (x64 and Win32) and `CHANGELOG.md` have the same version and the name "pGina Plus" |
| Optional core features | Defaults are off; PBKDF2; TLS policy with a local handshake; log rotation; service recovery; offline logon with simulated plugins; audit events; configuration export and import; configuration check (`CoreFeatureTests.cs`) |
| Optional plugin features | Detection of unreachable servers; account protection rules; Session Limit warnings; RADIUS against a local test server; LDAP escaping, filters and encoding; bcrypt and PBKDF2; both MySQL connectors against a minimal local test server (`PluginFeatureTests.cs`) |

If you **add** public API on purpose, the test fails until the baseline is updated:
run `Tests\bin\pGina.RegressionTests.exe --update-api-baseline` and commit
`Tests/api-baseline.txt` with your change. Never update it to hide a *removed* or
changed line: that breaks plugins. A new plugin must be added to
`Tests/RegressionTests/PluginLoadTests.cs`.

**Installer smoke test** (`Tests/InstallerSmokeTest.ps1`). It **installs** pGina Plus
silently, checks it, and uninstalls it again, so it runs only on the GitHub runner (a
new virtual machine for every run) or with `-Force` on a disposable test VM:

* files, the `pGina` service (automatic, running, pipe `pGinaPipe`)
* the credential provider in System32/SysWOW64 and its registration; the 64 bit
  provider is created through COM like LogonUI does and returns its logon tile;
  the 32 bit DLL loads with its runtime
* the default settings: every pGina Plus feature is off, and only the LocalMachine
  plugin is enabled (authentication and gateway), as in pGina 3.x
* the service log reports the version
* configuration export, check and import with `pGina.InstallUtil.exe`; the
  service starts with the optional core features enabled and restarts after its
  process was killed
* after the uninstall: service, credential provider, settings and files are gone
* a second silent install with `/CONFIG=` applies the configuration file

**SSHAuth test** (`Tests/SSHAuthTest.ps1`). It starts the OpenSSH server of Windows
and creates a temporary local user, so it also runs only on the GitHub runner (or
with `-Force` on a disposable VM). The SSHAuth plugin, with its 32 and 64 bit
native DLL, must accept the user's password over IPv4, IPv6 and `localhost`, and
reject a wrong password, an unknown user, a closed port and an unknown host.
It also checks the opt-in host-key fingerprint and known_hosts verification,
and UTF-8 credentials.

To run it on a disposable VM after a build:

1. Use an elevated Windows PowerShell (`Run as administrator`).
2. Install the OpenSSH Server optional feature if `sshd` is missing. The test
   starts `sshd` if it is installed.
3. From the repository root: `powershell -File Tests\SSHAuthTest.ps1 -Force`

The test creates and removes the local user `pgina-ssh-test`, and temporarily
changes `C:\ProgramData\ssh\sshd_config`. If `sshd` was already running, it is
left running. Windows OpenSSH advertises keyboard-interactive but does not send
a prompt, so a keyboard-interactive-only logon cannot succeed against that
server. Test keyboard-interactive against an SSH server that implements it.

Not covered: a real interactive logon, unlock or password-change tile (the
GitHub-hosted runner has no logon screen) and plugins against production LDAP,
MySQL, RADIUS or mail servers. The same goes for the parts of the 1.1.0 features
that need those servers or a real session: offline logon end to end, changes to
local accounts, the Session Limit message box, and writing audit events. Test
those in a VM.

## Debugging

* `pGina.Service.Console.exe` runs the service in a console window. Stop the
  `pGina` service first.
* The *Simulation* tab of the configuration tool runs the plugins without logging off.
* Credential provider: test in a virtual machine and attach a debugger to `LogonUI.exe`;
  keep a snapshot and a way to log on without pGina Plus.
