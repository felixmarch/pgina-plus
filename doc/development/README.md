[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](../plugins/README.md) · [FAQ](../faq.md) · [Development](README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# Development: building pGina plus

* Source: <https://github.com/felixmarch/pgina>
* Writing your own plugin: [Writing a plugin](plugins.md)

## Requirements

* **Visual Studio 2013** with C++ (toolset v120) and C#. Newer Visual Studio
  versions work if the v120 toolset is installed, or after retargeting the C++
  projects.
* .NET Framework 4.0 targeting pack
* Windows SDK (included with Visual Studio)
* For the installer: [NSIS 3](https://nsis.sourceforge.io/) with the
  [DotNetChecker](https://github.com/ProjectHuman/NsisDotNetChecker) plugin, and
  `vcredist_x86.exe` / `vcredist_x64.exe` (Visual C++ 2013) in `Installer\nsis`.

## Repository layout

| Folder | Content |
|---|---|
| `pGina/src` | Core: `pGina-3.x.sln` with Abstractions, Shared, Core, Service, Configuration, credential provider (C++), GINA (C++), tools |
| `Plugins/Core`, `Plugins/Contrib` | Plugins, one solution each |
| `Plugins/SDK` | Reference assemblies for plugins (refreshed by every core build) |
| `Installer/nsis` | NSIS installer |
| `doc` | This documentation |

## Build

From a *Developer Command Prompt for VS2013* in the repository root:

```
msbuild pGinaBuild.msbuild.xml
```

| Target | Builds |
|---|---|
| `BuildAll` (default) | `BuildCore`, `BuildPlugins`, `BuildNativePlugins` |
| `BuildCore` | `pGina/src/pGina-3.x.sln` for x64 and Win32 → `pGina/src/bin` |
| `BuildPlugins` | every `Plugins/**/*.sln` (Any CPU; native parts 32 bit) → `Plugins/Core/bin`, `Plugins/Contrib/bin` |
| `BuildNativePlugins` | 64 bit native parts of plugins (Kerberos `authdllx64.dll`) |
| `BuildSSHAuthNative` | *optional*, SSHAuth native DLLs; needs libssh2/OpenSSL/zlib, see [SSHAuth](../plugins/sshauth.md) |
| `Clean` | removes all outputs |

Then build the installer:

```
cd Installer\nsis
makensis pGinaInstaller.nsi
```

Result: `Installer\nsis\pGinaPlus-1.0.0-setup.exe`.

## Versions

* **Product version** (`AssemblyInformationalVersion`, `AssemblyFileVersion`,
  `Installer/nsis/pGinaInstaller.nsi` `VERSION`, and the VERSIONINFO of
  `CredentialProvider.rc` and `Gina.rc`): 1.0.0. Change all of them for a release.
* **Assembly version** (`AssemblyVersion` in `pGina/src/Core/Properties/SharedAssemblyInfo.cs`):
  the plugin API version, 3.2.4.1. Change it only if the plugin API changes
  incompatibly.

## Compatibility rules

pGina plus is a drop-in replacement for pGina 3.x. Please keep it that way:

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
  keep a snapshot and a way to log on without pGina plus.
