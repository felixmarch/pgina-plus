[Home](README.md) · [Download](download.md) · [Documentation](documentation.md) · [Plugins](plugins/README.md) · [FAQ](faq.md) · [Development](development/README.md) · [Support](support.md) · [Thanks](thanks.md)

---

# Download

## Current release: pGina Plus 1.0.3

* Releases and installers: <https://github.com/felixmarch/pgina-plus/releases>
* Source code of 1.0.3: tag [`v1.0.3`](https://github.com/felixmarch/pgina-plus/tree/v1.0.3)
* What changed: [CHANGELOG](../CHANGELOG.md), [FORK-MERGE.md](../FORK-MERGE.md)

The installer is called `pGinaPlus-1.0.3-setup.exe`. If a release has no installer
attached, build it from source as described in [Development](development/README.md),
or let GitHub build it for you (see [Building on GitHub](development/README.md#building-on-github)).
Installers of the latest development version are available as artifacts of the
[Build workflow runs](https://github.com/felixmarch/pgina-plus/actions/workflows/build.yml)
(you must be signed in to GitHub to download them).

## Requirements

| | |
|---|---|
| Windows 10, 11, Server 2016 and later (32 and 64 bit) | Recommended |
| Windows 7 SP1, 8.1, Server 2008 R2 / 2012 R2 | Should work, not tested with the Visual Studio 2026 build |
| Windows XP / Vista | **Not supported** any more (the VS 2026 toolset can't build for them); use pGina 3.2.4.1 |
| .NET Framework 4.0 or later (4.8 recommended) | Included in Windows 10/11. The installer checks for it and asks you to install it if missing. Optional features of 1.1.0: [modern TLS](core/security-maintenance.md#modern-tls) needs 4.5, the [current MySQL connector](plugins/mysql-auth.md#current-mysql-connector) and bcrypt need 4.6.2 |
| Visual C++ runtime 2015-2026 (x86 and x64) | Installed by the installer (selected by default); required by the credential provider |

## Versions

| Version | Notes |
|---|---|
| pGina Plus 1.1.0 *(unreleased)* | Optional [security and maintenance features](core/security-maintenance.md), offline logon, configuration export and import, plugin improvements. Plugin API 3.2.4.1. |
| pGina Plus 1.0.3 | SSHAuth native library built with libssh2 1.11.1 and WinCNG; IPv6 hosts, timeouts, retry of a failed key exchange. Plugin API 3.2.4.1. |
| pGina Plus 1.0.2 | Silent install (`/S`) fixed; regression tests and installer smoke test in the build. Plugin API 3.2.4.1. |
| pGina Plus 1.0.1 | Product name spelled "pGina Plus", installer built by GitHub Actions. Plugin API 3.2.4.1. |
| pGina Plus 1.0.0 | First release: pGina 3.2.4.1 plus the features of the pGina fork 3.9.9.12. Plugin API 3.2.4.1. |
| pGina 3.2.4.1 | Last release of the original pGina, <https://github.com/pgina/pgina> |
| pGina fork 3.9.9.x | <https://github.com/MutonUfoAI/pgina> |

pGina Plus reports its product version (for example in the configuration
tool and in the `%v` macro of the logon message) as **1.0.3**. The .NET assembly
version is kept at **3.2.4.1**, because that is the plugin API version: plugins
built for pGina 3.x bind to it unchanged.

## Upgrading

* **From pGina Plus 1.0.x:** run the new installer. Settings are kept and the new
  features stay off.
* **From pGina 3.x:** run the pGina Plus installer. It installs over pGina and keeps
  all settings. Nothing new is enabled.
* **From the pGina fork 3.9.9.x:** the fork keeps its settings in
  `HKLM\SOFTWARE\pGina3.fork` and installs into a different folder. Uninstall the
  fork, install pGina Plus and configure it again. Its plugins use the same GUIDs, so
  you can copy plugin settings from `...\pGina3.fork\Plugins\{GUID}` to
  `...\pGina3\Plugins\{GUID}`. The LDAP authorization/gateway rules of the fork have
  a different format and must be entered again.

See [Installation](install.md) for details.
