[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](../plugins/README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# Configuration

Start **pGina Plus Configuration** (`pGina.Configuration.exe` in the installation
folder) as an administrator. Changes are written with **Apply** or **Save & Close**.
Most settings take effect immediately; the service reads them for every logon.

## General tab

| Setting | Meaning |
|---|---|
| **pGina Service**: Status, Start, Stop | State of the `pGina` service |
| Show service status in logon UI | Show the service state on the logon tile |
| **Credential Provider/GINA Status**: Registered, Enabled | Register or enable the credential provider (or GINA) |
| **MOTD** | Message of the day shown on the tile. Macros: `%v` version, `%i` IP address, `%m` machine name, `%n` DNS name, `%d` date |
| **Tile Image** | Bitmap for the tile (empty = built-in logo) |
| **Unlock**: Use original username to unlock | Unlock with the name typed at logon (see [Logon process](logon-process.md#unlock)) |
| **Logon Progress Message** | Text shown while the plugins run, `%u` = user name |

## Plugin Selection tab

Lists all plugins found in the **search directories** (default `Plugins\Core` and
`Plugins\Contrib` of the installation folder; subfolders are searched too). Tick
the stages each plugin is used for: Authentication, Authorization, Gateway,
Notification, Change Password. **Configure...** opens the plugin's own settings.

## Plugin Order tab

The order in which the plugins of each stage run. See [Logon process](logon-process.md).

## Simulation tab

Test a logon without logging off: enter a user name and password and see the
result of every stage, the final user data and the local groups. *Use pGina
Service* runs the test in the real service; *Emulate pGina Service* runs the
plugins inside the configuration tool. **Show Log** shows the log of the run.

## Credential Provider Options tab (Windows 7 and later)

See [Credential provider and GINA](credential-provider.md).

## GINA Options tab (Windows XP only)

Only shown on Windows XP, which pGina Plus no longer supports: chained GINA and the
*Special Action* button.

## Advanced tab *(new in pGina Plus)*

All options are disabled by default.

| Option | Setting | See |
|---|---|---|
| Display the last logged on user name | `LastUsernameEnable` | [Windows accounts](windows-accounts.md#last-user-name) |
| Verify domain accounts against Active Directory without running the plugins | `EnableDomainLogon` | [Windows accounts](windows-accounts.md#domain-accounts) |
| ... but verify user names without a domain locally first | `PreferLocalAuthentication` | [Windows accounts](windows-accounts.md#domain-accounts) |
| Verify local accounts not created by pGina against the local SAM | `SkipPluginsForLocalAccounts` | [Windows accounts](windows-accounts.md#local-accounts-not-created-by-pgina) |
| Delay the shutdown while plugins finish their logoff work (minutes) | `PreshutdownTimeoutMinutes` | [Service options](service-options.md#shutdown-delay) |
| E-mail notification of errors | `notify_*` | [Service options](service-options.md#e-mail-notification) |
| NTP servers | `ntpservers` | [Service options](service-options.md#ntp-servers) |

## Security & Maintenance tab *(new in 1.1.0)*

All options are disabled by default. Restart the pGina service after changing them.

| Option | Setting | See |
|---|---|---|
| Let Windows choose the TLS version for all plugins | `UseSystemDefaultTls` | [Modern TLS](security-maintenance.md#modern-tls) |
| Write audit events for logons to the Windows event log | `AuditEvents` | [Audit events](security-maintenance.md#audit-events) |
| Allow offline logon with cached credentials | `OfflineLogon`, `OfflineLogonDays` | [Offline logon](offline-logon.md) |
| Rotate the log files | `LogRotation`, `LogRotationMaxSizeMB`, `LogRotationMaxFiles` | [Log rotation](security-maintenance.md#log-rotation) |
| Restart the pGina service automatically after a crash | `ServiceAutoRestart`, `ServiceAutoRestartDelaySeconds` | [Automatic service restart](security-maintenance.md#automatic-service-restart) |
| **Check configuration...** | | [Configuration check](security-maintenance.md#configuration-check) |
| **Export configuration...**, **Import configuration...** | | [Export and import](config-transfer.md) |

## Registry reference

Global settings in `HKLM\SOFTWARE\pGina3`:

| Value | Default | Meaning |
|---|---|---|
| `PluginDirectories` | `Plugins\Core`, `Plugins\Contrib` | Plugin search directories |
| `ServicePipeName` | `pGinaPipe` | Named pipe between credential provider and service |
| `MaxClients` | 25 | Concurrent pipe clients |
| `TraceMsgTraffic` | False | Log every pipe message (very verbose) |
| `Motd` | `pGina Plus %v` | Message of the day |
| `ShowServiceStatusInLogonUi` | True | |
| `TileImage` | | |
| `LogonProgressMessage` | `Logging on %u...` | |
| `UseOriginalUsernameInUnlockScenario` | False | |
| `CredentialProviderDefaultTile` | True | |
| `CredentialProviderFilters` | | Disabled credential providers |
| `HideUsernameField`, `HidePasswordField` | False | |
| `GinaPassthru`, `ChainedGinaPath`, `EnableSpecialActionButton`, `SpecialAction` | | GINA options |
| `IPlugin<Stage>_Order` | | Plugin order per stage |
| `{plugin GUID}` (DWORD) | | Stages the plugin is enabled for (bit mask) |
| `LastUsernameEnable`, `LastUsername` | False, empty | *new* |
| `EnableDomainLogon`, `PreferLocalAuthentication`, `SkipPluginsForLocalAccounts` | False | *new* |
| `PreshutdownTimeoutMinutes` | 0 | *new* |
| `notify_email`, `notify_smtp`, `notify_user`, `notify_pass` (encrypted), `notify_ssl`, `notify_cred` | empty / False | *new* |
| `ntpservers` | empty | *new* |
| `UseSystemDefaultTls` | False | *1.1.0:* modern TLS |
| `AuditEvents` | False | *1.1.0:* audit events in the event log |
| `OfflineLogon`, `OfflineLogonDays` (DWORD) | False, 14 | *1.1.0:* offline logon and its expiry in days |
| `LogRotation`, `LogRotationMaxSizeMB` (DWORD), `LogRotationMaxFiles` (DWORD) | False, 10, 5 | *1.1.0:* log rotation |
| `ServiceAutoRestart`, `ServiceAutoRestartDelaySeconds` (DWORD) | False, 10 | *1.1.0:* restart after a crash |
| `OfflineLogonCache` (subkey) | | *1.1.0:* cached credentials of the offline logon |

On/off values are stored as the strings `True` and `False`.

Plugin settings are in `HKLM\SOFTWARE\pGina3\Plugins\{GUID}`; the GUIDs are listed
in the [plugin overview](../plugins/README.md). Encrypted values can be set from
the command line with [`encryptsetting`](tools.md#encryptsetting-new). To back up
all settings or copy them to another computer, use
[export and import](config-transfer.md).
