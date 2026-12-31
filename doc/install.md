[Home](README.md) · [Download](download.md) · [Documentation](documentation.md) · [Plugins](plugins/README.md) · [FAQ](faq.md) · [Development](development/README.md) · [Support](support.md) · [Thanks](thanks.md)

---

# Installation

> **Test first.** pGina Plus replaces part of the Windows logon. Try your
> configuration on a test machine, or on a virtual machine with a snapshot, before
> you roll it out. Always keep a way to log on without pGina Plus; see
> [FAQ: I can't log on any more](faq.md#i-cant-log-on-any-more).

## Install

1. Log on as an administrator and run `pGinaPlus-1.1.0-setup.exe`.
2. Choose the components:
   * **pGina Plus** (required): the service, the configuration tool, and the
     credential provider. (Windows XP/Vista and the GINA are not supported any more.)
   * **Core plugins:** Local Machine, LDAP, MySQL, MySQL Logger, Single User,
     Session Limit, Drive Mapper, Sample.
   * **Contributed plugins:** Kerberos, HttpAuth, SSHAuth, MultiEmail, Email,
     RADIUS, Username Modification, Single User Switcher, scripting, pgSMB2.
   * **Visual C++ runtime (2015-2026):** selected by default and installed silently
     (x86, and x64 on 64-bit Windows). It is required by the credential provider; if
     a newer version is already installed, nothing changes.
3. At the end, the installer runs `pGina.InstallUtil.exe post-install`. This
   registers the service, registers the credential provider and sets default
   settings.
4. Start the **pGina Plus Configuration** tool (`pGina.Configuration.exe`) and
   configure the plugins. See [Configuration](core/configuration.md).

Installation folder: `C:\Program Files\pGina` (the same as pGina 3.x).

| Path | Content |
|---|---|
| `pGina.Service.ServiceHost.exe` | The pGina service (service name `pGina`) |
| `pGina.Configuration.exe` | Configuration tool |
| `encryptsetting.exe` | Store encrypted settings, see [Tools](core/tools.md) |
| `pGina.InstallUtil.exe` | Setup helper; also [exports and imports the configuration](core/config-transfer.md#command-line) |
| `ImagexEX.exe` | Helper of the pgSMB2 plugin |
| `Win32\`, `x64\` | Credential provider DLLs (32 bit for CredUI in 32-bit programs, 64 bit for LogonUI) |
| `Plugins\Core\`, `Plugins\Contrib\` | Plugins (plus native helper DLLs and `proquota.exe`) |
| `lib\mysql\` | Optional libraries of the [MySQL plugins](plugins/mysql-auth.md#current-mysql-connector) |
| `log\` | Log files |

Settings are stored in `HKLM\SOFTWARE\pGina3`, plugin settings in
`HKLM\SOFTWARE\pGina3\Plugins\{plugin GUID}`.

## Upgrade from pGina 3.x

Run the installer over the existing installation. Everything is kept: the
settings, the enabled plugins and their order. The new features stay disabled
until you enable them.

From 1.1.0 on, the installer stops a running pGina service before it replaces
the files and starts it again afterwards. If the service can't be stopped, the
installer ends with exit code 4. Close the configuration tool before you upgrade.

**pGina Plus 1.0.3 and earlier:** their installers copy the files while the
service is still running, so files in use stay at the old version. Stop the
service first (`net stop pGina`) when you upgrade with one of these installers.

Two changes need your attention:

* The **LDAP plugin** now offers a certificate host name check. Existing
  configurations keep the old behavior; enable the check on the plugin's
  *Advanced* tab (see [LDAP](plugins/ldap.md#certificate-host-name-verification)).
* Accounts created by the **Local Machine** plugin from now on are marked with the
  description `pGina created`. Accounts created by older versions are not marked.
  This matters only if you enable
  [*Skip plugins for local accounts*](core/windows-accounts.md#local-accounts-not-created-by-pgina)
  or the [account protection](plugins/local-machine.md#existing-accounts) of the
  Local Machine plugin.

## Silent install

The NSIS installer supports `/S` (silent) and `/D=<folder>` (installation folder,
must be the last option):

```
pGinaPlus-1.1.0-setup.exe /S
```

**pGina Plus 1.0.1 and earlier (and pGina 3.x):** their installers set the
installation folder only when the window opens, so a silent install (`/S`) without
`/D=` has no installation folder. Use `/S /D=C:\Program Files\pGina` with these
versions. Fixed in 1.0.2.

### Apply a configuration during installation *(new in 1.1.0)*

```
pGinaPlus-<version>-setup.exe /S /CONFIG="C:\deploy\pgina-config.xml" /CONFIGPASSFILE="C:\deploy\pass.txt"
```

`/CONFIG=` names a configuration exported on another computer, which is applied
before the service starts. `/CONFIGPASSFILE=` names a text file with the
passphrase, if the export is protected. See
[Export and import the configuration](core/config-transfer.md#silent-installation-with-a-configuration).

## Uninstall

Use *Apps & features* (or `pGina-Uninstall.exe` in the installation folder). The
uninstaller can optionally also delete the configuration (`HKLM\SOFTWARE\pGina3`)
and the log files.
