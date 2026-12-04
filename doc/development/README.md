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
| `Plugins/SDK` | Reference assemblies for plugins (refreshed by every core build) |
| `Installer/nsis` | NSIS installer |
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
| `BuildSSHAuthNative` | *optional*, SSHAuth native DLLs; needs libssh2/OpenSSL/zlib, see [SSHAuth](../plugins/sshauth.md) |
| `Installer` | `BuildAll`, copies `vc_redist.x86.exe`/`vc_redist.x64.exe` from Visual Studio and runs NSIS → `Installer\nsis\pGinaPlus-<version>-setup.exe` |
| `Clean` | removes all outputs |

Options: `/p:MakeNsis=<path to makensis.exe>` (default `C:\Program Files (x86)\NSIS\makensis.exe`),
`/p:VCRedistDir=<folder with vc_redist.*.exe>`.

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
2. Commit, then tag and push: `git tag v1.0.1` and `git push origin master v1.0.1`.
   The build fails if the tag doesn't match `VERSION` in `pGinaInstaller.nsi`.
3. When the workflow has finished, review the draft release on GitHub, write
   the release notes and publish it.

The installers built by GitHub are not code-signed (neither are local builds).

## Versions

* **Product version** (`AssemblyInformationalVersion`, `AssemblyFileVersion`,
  `Installer/nsis/pGinaInstaller.nsi` `VERSION`, and the VERSIONINFO of
  `CredentialProvider.rc` and `Gina.rc`): 1.0.1. Change all of them for a release.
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

## Debugging

* `pGina.Service.Console.exe` runs the service in a console window. Stop the
  `pGina` service first.
* The *Simulation* tab of the configuration tool runs the plugins without logging off.
* Credential provider: test in a virtual machine and attach a debugger to `LogonUI.exe`;
  keep a snapshot and a way to log on without pGina Plus.
