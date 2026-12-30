[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# Session Limit plugin

GUID `D73131D7-7AF2-47BB-BBF4-4F8583B44962` · Stage: notification

Logs off sessions after a time limit.

| Setting | Meaning |
|---|---|
| Global time limit (minutes) (`GlobalLimit`) | Sessions are logged off after this time. `0` = never |

Only sessions logged on through pGina Plus are limited.

## Warning before logoff *(new in 1.1.0)*

By default users are logged off without notice. The **Warning before logoff...**
button at the bottom of the plugin settings opens these options:

| Option | Setting | Default |
|---|---|---|
| Warn users before their session is logged off | `WarnBeforeLogoff` | off |
| Minutes before the logoff | `WarningMinutes` | `5,1` |
| Title | `WarningTitle` | `Session time limit` |
| Message | `WarningMessage` | `Your session will end in %m minute(s). Please save your work and log off.` |

* `WarningMinutes` takes one or more whole numbers from 1 to 1440, separated by
  commas. Each warning appears once per session.
* In the message, `%m` is the number of minutes left, `%l` the time limit in
  minutes, and `\n` starts a new line.

The warning is a message box on top of the other windows in the user's session,
also over Remote Desktop. It doesn't delay the logoff and closes by itself when
the time is up.

Sessions are checked once a minute, so a warning can appear up to about 30
seconds early or late. The message shows the actual remaining time. If a warning
time is longer than the limit itself, that warning appears at the first check
after logon.
