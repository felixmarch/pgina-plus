[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# scripting plugin *(new)*

GUID `EA94CEBF-6ED1-454A-B333-81C4FAD61FA4` · Stages: authentication,
authorization, gateway, notification, change password (from the pGina fork)

Runs your own commands in the stages of a logon. Enable the plugin for each stage
whose scripts should run.

> **Remove the default entries** before you enable the plugin. The defaults are
> examples that write test output, including the password, to text files.

## Script lists

| Stage | System context | User context |
|---|---|---|
| Authentication | `authe_sys` | |
| Authorization | `autho_sys` | |
| Gateway | `gateway_sys` | |
| Notification | `notification_sys` | `notification_usr` |
| Change Password | `changepwd_sys` | `changepwd_usr` |

* **System context:** runs as LocalSystem and the stage waits for the script. In
  authentication, authorization, gateway and change password a failing script
  fails the stage; in notification it is only logged.
* **User context:** runs in the user's session as the user. At logoff it runs with
  the user's credentials after the session has ended.

Every entry is `pwd<TAB>command`, or for notification
`pwd<TAB>logon<TAB>logoff<TAB>command`:

* `pwd` (True/False): whether `%p`/`%b` (passwords) may be substituted,
* `logon` / `logoff`: run at logon and/or logoff (notification only).

The plugin never authenticates or authorizes a user **on its own**: in those
stages it succeeds only if another plugin succeeded, so put it **after** the
real authentication/authorization plugins in the plugin order.

Additional, per-user scripts can come from LDAP with the
[attribute converter](ldap.md#attribute-converter) (`script_*` properties).

## Macros

| Macro | Value |
|---|---|
| `%u` | user name |
| `%o` | original user name (as typed) |
| `%p` | password (only with pwd = True; logged as `*****`) |
| `%b` | old password (change password, only with pwd = True) |
| `%s` | SID of the user |
| `%e` | password expired (True/False) |
| `%i` | session ID |
| `%Ae` `%Ao` `%Gw` | GUIDs of the plugins that succeeded in authentication, authorization and gateway |

Environment variables (`%PUBLIC%`, ...) are expanded by Windows.

## Logoff

Notification scripts run only for accounts created by pGina Plus (description
`pGina created`, see [Local Machine](local-machine.md)). At logoff the plugin waits
until the session is gone (at most 15 minutes) before it runs the logoff
scripts. Meanwhile new logons of that user are rejected, and a configured
[shutdown delay](../core/service-options.md#shutdown-delay) holds the shutdown.

## Example

Log every logon to a file (system context, logon only):

```
False	True	False	cmd.exe /c echo %u logged on in session %i>>C:\pGinaLogons.txt
```
