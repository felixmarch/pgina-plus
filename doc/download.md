[Home](README.md) · [Download](download.md) · [Documentation](documentation.md) · [Plugins](plugins/README.md) · [FAQ](faq.md) · [Development](development/README.md) · [Support](support.md) · [Thanks](thanks.md)

---

# Download

## Current release: pGina plus 1.0.0

* Releases and installers: <https://github.com/felixmarch/pgina/releases>
* Source code of 1.0.0: tag [`v1.0.0`](https://github.com/felixmarch/pgina/tree/v1.0.0)
* What changed: [CHANGELOG](../CHANGELOG.md), [FORK-MERGE.md](../FORK-MERGE.md)

The installer is called `pGinaPlus-1.0.0-setup.exe`. If a release has no installer
attached, build it from source as described in [Development](development/README.md).

## Requirements

| | |
|---|---|
| Windows 7, 8, 8.1, 10, 11, Server 2008 R2 and later (32 and 64 bit) | Credential Provider |
| Windows XP / Server 2003 | GINA (legacy) |
| .NET Framework 4.0 or later | The installer checks for it and installs it if needed |
| Visual C++ 2013 redistributable | Optional installer component, needed by the native parts |

## Versions

| Version | Notes |
|---|---|
| pGina plus 1.0.0 | First release: pGina 3.2.4.1 plus the features of the pGina fork 3.9.9.12. Plugin API 3.2.4.1. |
| pGina 3.2.4.1 | Last release of the original pGina, <https://github.com/pgina/pgina> |
| pGina fork 3.9.9.x | <https://github.com/MutonUfoAI/pgina> |

pGina plus reports its product version (for example in the configuration
tool and in the `%v` macro of the logon message) as **1.0.0**. The .NET assembly
version is kept at **3.2.4.1**, because that is the plugin API version: plugins
built for pGina 3.x bind to it unchanged.

## Upgrading

* **From pGina 3.x:** run the pGina plus installer. It installs over pGina and keeps
  all settings. Nothing new is enabled.
* **From the pGina fork 3.9.9.x:** the fork keeps its settings in
  `HKLM\SOFTWARE\pGina3.fork` and installs into a different folder. Uninstall the
  fork, install pGina plus and configure it again. Its plugins use the same GUIDs, so
  you can copy plugin settings from `...\pGina3.fork\Plugins\{GUID}` to
  `...\pGina3\Plugins\{GUID}`. The LDAP authorization/gateway rules of the fork have
  a different format and must be entered again.

See [Installation](install.md) for details.
