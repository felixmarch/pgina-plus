[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](../plugins/README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# Export and import the configuration *(new in 1.1.0)*

pGina Plus can write its whole configuration to an XML file and read it back on
the same or on another computer. Use it for backups, to copy a tested setup to
many computers, or to configure pGina Plus during a silent installation.

Unlike a plain registry export, this also carries stored passwords and other
secrets. In the registry they are encrypted for one computer only; in the file
they are protected with a passphrase you choose.

## In the configuration tool

On the **Security & Maintenance** tab:

* **Export configuration...** saves pending changes, asks for a file name and
  then for a passphrase.
* **Import configuration...** asks for the file and, if needed, its passphrase.
  It shows how many settings will be imported and asks for confirmation. After
  the import the configuration tool restarts. Restart the pGina service as well.

## Secrets and the passphrase

| Export | Result |
|---|---|
| With a passphrase (at least 8 characters) | Secrets are included in encrypted form, and the whole file is protected against modification. The import needs the same passphrase |
| Without a passphrase | Secrets are left out and listed in the result. On import, the target computer keeps its current values for them |

Secrets are all values that pGina or a plugin stores encrypted (LDAP search
password, RADIUS shared secret, MySQL and Single User passwords, SMTP password,
...) and the drive mappings of [Drive Mapper](../plugins/drive-mapper.md) if they
contain a password. On import they are encrypted again for the target computer.

The keys are derived from the passphrase with PBKDF2-SHA256 (200,000
iterations). Secrets are encrypted with AES-256-CBC, and an HMAC-SHA256 covers
the entire file. A modified protected file is rejected.

* All other settings, such as server and user names, are readable in the file.
* Passwords that you put into ordinary settings, for example on a script command
  line, are not recognized as secrets.
* There is no way to recover a forgotten passphrase.

> A configuration file decides who can log on and which scripts run as SYSTEM.
> Only import files you trust, and use a passphrase for files you distribute.

## What is transferred

Everything below `HKLM\SOFTWARE\pGina3`: global settings, enabled plugins, plugin
order and the settings of all plugins, including third-party plugins.

Adapted to the target computer:

* Paths inside the installation folder in `PluginDirectories` and `TileImage`.
* The `Domain` of Single User and Single User Switcher, if it was the name of the
  source computer.

Never transferred: the last user name, the [offline logon](offline-logon.md)
cache, and the Local Machine lists of pending cleanups and managed accounts
(`CleanupUsers`, `ManagedAccounts`).

Not included: files that settings refer to (certificates, `known_hosts`, scripts,
tile images), third-party plugin DLLs, `log4net.config`, and whether the
credential provider is registered.

An import **merges**: settings in the file replace the current values, and
settings that are not in the file stay unchanged. The file is checked completely
before anything is written.

## Command line

Run `pGina.InstallUtil.exe` in an administrator prompt, with the installation
folder as the current directory:

```
pGina.InstallUtil.exe export-config <file> [--passphrase-file <file>]
pGina.InstallUtil.exe import-config <file> [--passphrase-file <file>]
pGina.InstallUtil.exe check-config  <file> [--passphrase-file <file>]
pGina.InstallUtil.exe post-install --config <file> [--passphrase-file <file>]
```

| Command | Effect |
|---|---|
| `export-config` | Writes the configuration to the file |
| `import-config` | Applies the file. Restart the service afterwards (`Restart-Service pGina`) |
| `check-config` | Checks the file and the passphrase without changing anything |
| `post-install --config` | Applies the file, then installs and starts the service and registers the credential provider. If the file is invalid, nothing else is done |

The passphrase is the first line of the passphrase file. Without
`--passphrase-file`, the environment variable `PGINA_CONFIG_PASSPHRASE` is used.
The passphrase can't be given on the command line, where other programs could
see it.

| Exit code | Meaning |
|---|---|
| 0 | Success |
| 1 | Unexpected error |
| 2 | Invalid arguments, or the passphrase file is missing or empty |
| 3 | The configuration file is invalid, the passphrase is wrong or missing, or the file couldn't be read or written |

Messages are also written to `log\pGina.InstallUtil_log.txt` below the current
directory.

## Silent installation with a configuration

```
pGinaPlus-<version>-setup.exe /S /CONFIG="C:\deploy\pgina-config.xml" /CONFIGPASSFILE="C:\deploy\pass.txt"
```

The installer applies the configuration before it starts the service for the
first time. `/CONFIGPASSFILE=` is optional; `PGINA_CONFIG_PASSPHRASE` works here
too. If you also use `/D=`, it must come last.

* If one of the files doesn't exist, the installer exits with code 3 before
  installing anything.
* If the configuration is invalid or the passphrase is wrong, the installer exits
  with the error code of `pGina.InstallUtil.exe`. The program files have been
  copied by then, but the service and the credential provider are not set up.
  On an upgrade, the installer starts the service again if it was running before.
  Run `check-config` on a test machine before a rollout.
* If a running pGina service can't be stopped, the installer exits with code 4.
* Delete the passphrase file after the deployment.

## File format

```xml
<?xml version="1.0" encoding="utf-8"?>
<pGinaConfiguration version="1">
  <key path="">
    <value name="Motd" type="string">Welcome to %m</value>
    <value name="AuditEvents" type="string">True</value>
    <value name="OfflineLogonDays" type="dword">14</value>
    <value name="IPluginAuthentication_Order" type="multistring">
      <item>0f52390b-c781-43ae-bd62-553c77fa4cf7</item>
    </value>
    <value name="0f52390b-c781-43ae-bd62-553c77fa4cf7" type="dword">14</value>
  </key>
  <key path="Plugins\0f52390b-c781-43ae-bd62-553c77fa4cf7">
    <value name="LdapHost" type="multistring">
      <item>ldap.example.org</item>
    </value>
    <value name="EscapeUsernames" type="string">True</value>
  </key>
</pGinaConfiguration>
```

* `path` is relative to `HKLM\SOFTWARE\pGina3`; an empty path is that key itself.
* Types: `string`, `expandstring`, `multistring` (one `<item>` per entry),
  `dword`, `qword` and `binary` (Base64).
* On/off settings are the strings `True` and `False`. Numbers are usually
  `dword`. Keep the type that an export shows.
* The value named after a plugin GUID enables its stages: 2 authentication,
  4 authorization, 8 gateway, 16 notification, 32 change password. To set its
  position, list the GUID in lower case in the matching `IPlugin..._Order`
  value. Enabled plugins that aren't listed run last.
* `{PGINA_INSTALLDIR}` at the start of `PluginDirectories` and `TileImage` stands
  for the installation folder.

You can write or edit an unprotected file by hand, for example to roll out a few
settings. A protected file can't be edited; change the settings on the source
computer and export again.
