[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](../plugins/README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# Security and maintenance *(new in 1.1.0)*

pGina Plus 1.1.0 adds optional features for security, operations and deployment.
**Every option is off by default.** Until you turn one on, logons, plugins and
settings behave as before. The configuration check and the export and import of
the configuration only run when you start them.

## Overview

The global options are on the **Security & Maintenance** tab of the
[configuration tool](configuration.md). Save them with **Apply** or
**Save & Close** and then **restart the pGina service**.

| Feature | Setting | Default |
|---|---|---|
| [Modern TLS](#modern-tls) | `UseSystemDefaultTls` | off |
| [Audit events](#audit-events) | `AuditEvents` | off |
| [Offline logon](offline-logon.md) | `OfflineLogon`, `OfflineLogonDays` | off, 14 days |
| [Log rotation](#log-rotation) | `LogRotation`, `LogRotationMaxSizeMB`, `LogRotationMaxFiles` | off, 10 MB, 5 files |
| [Automatic service restart](#automatic-service-restart) | `ServiceAutoRestart`, `ServiceAutoRestartDelaySeconds` | off, 10 seconds |
| [Configuration check](#configuration-check) | button **Check configuration...** | |
| [Export and import](config-transfer.md) | buttons **Export configuration...**, **Import configuration...** | |

The plugin options are in the settings dialog of each plugin:

| Plugin | Where | Features |
|---|---|---|
| [Local Machine](../plugins/local-machine.md#account-protection-new-in-110) | **Account protection...** | Protect existing local accounts, keep unchanged passwords, stronger random passwords |
| [RADIUS](../plugins/radius.md#security-and-groups-new-in-110) | **Security and groups...** | Message-Authenticator, map reply attributes to groups |
| [LDAP](../plugins/ldap.md#optional-features-tab-new-in-110) | tab **Optional features** | Nested AD groups, RFC 3062 password change, escaping, clearer AD messages |
| [MySQL](../plugins/mysql-auth.md#optional-features-new-in-110) | **Optional features...** | Current connector, bcrypt and PBKDF2 hashes |
| [MySQL Logger](../plugins/mysql-logger.md#optional-features-new-in-110) | **Optional features...** | Current connector, `NULL` for open sessions |
| [Session Limit](../plugins/session-limit.md#warning-before-logoff-new-in-110) | **Warning before logoff...** | Warn users before they are logged off |
| [SSHAuth](../plugins/sshauth.md#send-the-password-only-once) | below the keyboard-interactive option | Send the password only once |

The buttons open a small dialog. Its changes are stored when you save the
plugin's main dialog. Most plugin options are only written to the registry after
you change them.

## Modern TLS

Setting: **Let Windows choose the TLS version for all plugins (TLS 1.2 / 1.3)**
(`UseSystemDefaultTls`).

pGina is built for .NET Framework 4.0. Programs built for that version only offer
SSL 3.0 and TLS 1.0, which most servers refuse today. With this option the
service and the configuration tool use current TLS versions:

| Installed .NET Framework | Result |
|---|---|
| 4.7 or later | Windows chooses the TLS version: TLS 1.2, and TLS 1.3 where Windows supports it |
| 4.5 to 4.6.2 | TLS 1.2, 1.1 and 1.0 are offered |
| 4.0 | Nothing changes; the log says that .NET Framework 4.5 is needed |

The log of the service reports the result at start, for example
`Modern TLS enabled: Windows chooses the TLS version.`

Affected connections:

* [HttpAuth](../plugins/httpauth.md) with an `https://` address,
* [Email](../plugins/email-auth.md) and [MultiEmail](../plugins/multi-email.md) with SSL,
* [e-mail notifications](service-options.md#e-mail-notification) with SSL,
* third-party plugins that use `WebRequest`, `WebClient` or `SmtpClient`.

The [LDAP](../plugins/ldap.md) plugin uses the TLS of Windows and is not affected.
For the MySQL plugins, TLS 1.2 comes with the
[current MySQL connector](../plugins/mysql-auth.md#current-mysql-connector).

Certificate checks stay the same. When you enable the option, the configuration
tool applies it to itself right away, so that connection tests in plugin dialogs
use it. Restart the tool after disabling the option.

## Audit events

Setting: **Write audit events for logons to the Windows event log**
(`AuditEvents`).

The service writes one event per logon attempt and password change to the
**Application** event log with the source **`pGinaAudit`**. Monitoring and SIEM
tools can collect these events with the usual Windows event forwarding.

| Event ID | Level | Meaning |
|---|---|---|
| 4100 | Information | Logon succeeded |
| 4101 | Warning | Logon failed |
| 4102 | Information | Logon succeeded with cached credentials ([offline logon](offline-logon.md)) |
| 4110 | Information | Password change succeeded |
| 4111 | Warning | Password change failed |

Example of event 4100:

```
pGina logon succeeded.

User name: jdoe
Account: PC01\jdoe
Type: Login
Session: 2
Stage: Authentication
Decided by: LDAP (0f52390b-c781-43ae-bd62-553c77fa4cf7)
Groups: Users, Staff
```

| Field | Content |
|---|---|
| `User name` | The name the user typed |
| `Account` | The Windows account handed to Windows, `-` after a failure |
| `Type` | `Login`, `Unlock` or `CredUI` (UAC, "Run as") |
| `Session` | Windows session number |
| `Stage` | `Authentication` after a success; after a failure the stage that denied the logon |
| `Decided by` | Name and GUID of the plugins that accepted the user, or of the plugin(s) that denied the logon. `Windows account check (...)` for [Windows accounts](windows-accounts.md) handled without plugins, `pGina service` for internal errors and pending logoff work |
| `Groups` | Groups collected by the plugins (success only) |
| `Offline logon` | `yes`, if an offline logon failed in a later stage |
| `Message` | First line of the error message (failure only) |

Password change events contain `User name`, `Domain`, `Decided by` and, after a
failure, `Message`.

To list the events in PowerShell:

```powershell
Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = 'pGinaAudit' } -MaxEvents 20 |
    Format-List TimeCreated, Id, Message
```

* The source is registered when the first event is written.
* An event records the decision of pGina Plus. Windows can still refuse the
  logon afterwards, for example because of a logon rights policy.
* Simulations with *Use pGina Service* write events too; simulations with
  *Emulate pGina Service* don't.
* Events never contain passwords. Line breaks in values are replaced and long
  values are shortened. If an event can't be written, the logon continues and
  the pGina log records the problem.

> By default ordinary users can read the Application event log, so they can see
> user names, groups and error messages. Restrict access to that log if this
> matters in your environment. Users who type their password into the user name
> field will also have it recorded there.

## Log rotation

Setting: **Rotate the log files** (`LogRotation`).

Without this option the [log files](tools.md#log-files) grow without limit. With
it, a new file is started when the log reaches the configured size.

| Setting | Default | Range | Meaning |
|---|---|---|---|
| `LogRotationMaxSizeMB` | 10 | 1–10240 | Size in MB at which a new file starts |
| `LogRotationMaxFiles` | 5 | 1–100 | Number of old files kept |

The newest old file is `pGina.Service.ServiceHost_log.1.txt`, followed by `.2.txt`
and so on. Older files beyond the limit are deleted. The same applies to the log
of the configuration tool.

* The size is checked about every 50 log entries, so a file can be slightly
  larger than the limit. An existing log that is already over the limit is
  rotated when the service starts.
* If another program holds the file open, rotation is tried again later.
* `log4net.config` is not modified. Rotation applies to its `bigfile` appender
  and stays active when that file is edited. If you replaced `bigfile` with
  another appender type or changed its locking model, your setup is left alone
  and the log contains a warning.

## Automatic service restart

Setting: **Restart the pGina service automatically after a crash**
(`ServiceAutoRestart`), with the delay `ServiceAutoRestartDelaySeconds`
(default 10, range 1–3600).

This configures the recovery actions of the `pGina` service in Windows, the same
ones shown on the *Recovery* tab in `services.msc`:

| Crash | Restart after |
|---|---|
| First and second | the configured delay |
| Third and later | six times the configured delay (60 seconds by default) |

The counter is reset after one day without a crash. Check the result with
`sc.exe qfailure pGina`.

* The actions are set when you save the option, when a configuration is imported,
  and whenever the service starts, so they survive a reinstallation.
* Turning the option off in the configuration tool removes the recovery actions.
  If you turn it off directly in the registry, remove them yourself with
  `sc.exe failure pGina reset= 0 actions= ""`.
* While the option is off, recovery actions that you configured by hand are kept.
* Only an unexpected end of the service process counts as a crash. Stopping the
  service normally doesn't trigger a restart, and neither does a hanging service.
* After a restart the service no longer knows the logon data of sessions that
  were already open. Notification plugins receive later events of those sessions
  without that data, and Session Limit no longer tracks them.

## Configuration check

**Check configuration...** saves your pending changes and then examines the saved
configuration for risky or incomplete settings. The check itself changes nothing
and doesn't contact any server. Only plugins that are enabled for at least one
stage are examined.

| Severity | Meaning |
|---|---|
| **Error** | Logons are likely to fail, or to be accepted without a real check |
| **Warning** | A risky setting |
| **Note** | A suggestion |

**Copy to clipboard** copies the list, for example for a support request.

| Area | Examples of what is checked |
|---|---|
| General | Service not running; no authentication plugin; no gateway for external users; hidden password field; incomplete or unencrypted e-mail notification, SMTP port 465; log file over 100 MB |
| TLS, offline logon | TLS in use while modern TLS is off; offline logon without a supporting plugin, undermined by Local Machine authentication, or valid for more than 90 days |
| Local Machine | External users can take over existing local accounts; everyone becomes administrator; Local Machine runs before other gateway plugins |
| LDAP | No server; no encryption or certificate check; missing certificate file; SSL on port 389; empty passwords allowed; incomplete search; users allowed when the server is down |
| RADIUS | Missing server or secret; short secret; Message-Authenticator not required |
| SSHAuth | Host key not verified or incompletely configured; no authentication method left |
| MySQL, MySQL Logger | Classic connector; missing connector files; unencrypted connection; skipped revocation check; default password; missing tables; zero dates for open sessions |
| HttpAuth, Kerberos, Email, MultiEmail | Missing or unencrypted server |
| Sample | Enabled for authentication (it accepts any password) |
| Single User, Single User Switcher | No shared account or password; required plugin not enabled |
| scripting | Example scripts that write passwords to a file; password on the command line |
| Session Limit | No limit set; logoff without warning |

Stored secrets that can't be decrypted on this computer, for example after a
manual registry copy, are reported as errors.

The check knows the plugins shipped with pGina Plus. An empty result doesn't
replace a test logon on the [Simulation tab](configuration.md#simulation-tab).
