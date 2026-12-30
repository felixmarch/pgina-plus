[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](../plugins/README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# Tools and logs

## Log files

Log files are written to the `log` folder of the installation folder, for example
`C:\Program Files\pGina\log\`:

| File | Written by |
|---|---|
| `pGina.Service.ServiceHost_log.txt` | The service: all plugins, every logon |
| `pGina.Configuration_log.txt` | The configuration tool (and simulations that emulate the service) |

The logging is configured in `log4net.config` in the installation folder (log4net
1.2.x syntax). The service logs its product version and plugin API version at
start, for example `Starting service: pGina Plus 1.0.3 (plugin API 3.2.4.1)`.

`TraceMsgTraffic = True` in `HKLM\SOFTWARE\pGina3` additionally logs every message
between the credential provider and the service (very verbose).

*New in 1.1.0:* [log rotation](security-maintenance.md#log-rotation) limits the
size of the log files and keeps older ones as `<name>.1.txt`, `<name>.2.txt`, ...

## Audit events *(new in 1.1.0)*

Logon results and password changes can be written to the Windows Application
event log with the source `pGinaAudit`. See
[Audit events](security-maintenance.md#audit-events).

## Configuration check *(new in 1.1.0)*

**Check configuration...** on the *Security & Maintenance* tab lists risky or
incomplete settings. See
[Configuration check](security-maintenance.md#configuration-check).

## Export and import *(new in 1.1.0)*

`pGina.InstallUtil.exe export-config`, `import-config` and `check-config` transfer
the configuration, including secrets, between computers. See
[Export and import the configuration](config-transfer.md#command-line).

## Simulator

The **Simulation** tab of the configuration tool runs a logon with the current
configuration and shows the result of every stage. See [Configuration](configuration.md#simulation-tab).

## encryptsetting *(new)*

Stores an encrypted (DPAPI, machine scope) value in the pGina settings. It is
meant for scripted deployments, for example to set a plugin's search password
without opening the configuration tool:

```
encryptsetting.exe <setting> <value> [plugin GUID]
```

* Without a GUID the value is written to `HKLM\SOFTWARE\pGina3`.
* With a GUID it is written to `HKLM\SOFTWARE\pGina3\Plugins\{GUID}`.

Example: the LDAP plugin's search password:

```
encryptsetting.exe SearchPW "my secret" 0f52390b-c781-43ae-bd62-553c77fa4cf7
```

Exit codes: `0` ok, `1` verification failed, `2` error, `3` usage, `4` invalid
GUID. Run it as administrator. The value is visible in the command line (process
list, shell history) while it runs.
