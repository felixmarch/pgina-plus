[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](../plugins/README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# Credential provider and GINA

## The pGina plus tile

On Windows 7 and later, pGina plus adds a tile to the logon screen with:

* the tile image (General tab, *Tile Image*),
* the message of the day (*MOTD*, macros `%v` `%i` `%m` `%n` `%d`),
* user name and password fields,
* the service status, if *Show service status in logon UI* is set or the service is
  not reachable. Without the service, the fields are hidden.

The same tile is used to **unlock** the workstation, to **change a password**
(Ctrl+Alt+Del, *Change a password*), and in **CredUI** dialogs (UAC, "Run as",
network credentials).

## Credential Provider Options tab

| Option | Meaning |
|---|---|
| Request pGina tile to be the default | Select the pGina plus tile automatically |
| Hide username field / Hide password field | For plugins that get the credentials elsewhere (smart card, biometrics, ...). The submit button then moves next to the remaining field or the MOTD |
| Disable Credential Providers | Filter other credential providers (for example the Microsoft password provider) per scenario: logon, unlock, change password, CredUI |

> **Careful when disabling the Microsoft password provider.** If pGina plus cannot
> log you on, you may lock yourself out. Keep a way back; see
> [FAQ](../faq.md#i-cant-log-on-any-more).

## Last user name *(new)*

With **Advanced → Display the last logged on user name** (`LastUsernameEnable`),
the service stores the user name of the last successful logon in `LastUsername`.
The tile then fills it into the user name field and puts the cursor in the
password field.

## Empty passwords *(new)*

The credential provider now passes an empty password to Windows instead of failing.
Whether an empty password is accepted is still decided by the plugins (for example,
LDAP *Allow empty passwords*) and by Windows policy.

## GINA (Windows XP, no longer supported)

The source still contains the GINA of pGina 3.x, which showed a logon dialog on
Windows XP and chained to `MSGINA.DLL`. pGina plus is built with the Visual Studio
2026 toolset, which can't produce Windows XP binaries, so the installer no longer
installs the GINA and refuses to run on Windows XP and Vista. Use pGina 3.2.4.1 there.
