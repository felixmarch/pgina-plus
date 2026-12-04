[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](../plugins/README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# Architecture

pGina plus has three parts:

```mermaid
flowchart LR
    U[User at the logon screen] --> CP["Credential Provider<br/>(pGinaCredentialProvider.dll)<br/>or GINA (pGinaGINA.dll)"]
    CP -- named pipe 'pGinaPipe' --> S["pGina service<br/>(pGina.Service.ServiceHost.exe)"]
    S --> PD[Plugin driver]
    PD --> A[Authentication plugins]
    PD --> Z[Authorization plugins]
    PD --> G[Gateway plugins]
    S -- session events --> N[Notification plugins]
    CP -- user name, domain, password --> W[Windows / LSA]
```

## Credential Provider / GINA (native code)

On Windows 7 and later, the **credential provider** is a COM DLL loaded by
LogonUI. It shows the pGina plus tile (user name, password, message of the day)
for logon, unlock, change password and CredUI ("Run as", UAC). When the user
submits the tile, it sends the credentials to the service through the named pipe
`\\.\pipe\pGinaPipe` and waits for the result.

If the plugins accept the logon, the service answers with the **final** user name,
domain and password. Plugins may change these; for example, the Local Machine
plugin creates a local account, or Single User maps everybody to one account. The
credential provider passes them to Windows, which performs the actual logon. So in
the end, Windows always logs on to a real Windows account (local or domain).

On Windows XP the **GINA** did the same job in pGina 3.x; pGina plus no longer
supports Windows XP (see [Credential provider](credential-provider.md#gina-windows-xp-no-longer-supported)).

If the service is not running, the tile shows the service status and hides the
user name and password fields.

## The pGina service (managed code)

The service (`pGina`) runs as LocalSystem. It loads the plugins from the plugin
folders (`Plugins\Core`, `Plugins\Contrib` by default), answers the requests of
the credential provider and passes Windows session events (logon, logoff, lock,
unlock, ...) to the notification plugins.

For every logon it creates a **plugin driver** with a fresh set of session
properties. The driver runs the enabled plugins stage by stage, as described in
[Logon process](logon-process.md).

## Plugins

A plugin is a .NET assembly in a plugin folder that implements one or more of
these interfaces:

| Interface | Stage / purpose |
|---|---|
| `IPluginAuthentication` | Is the user who he claims to be? |
| `IPluginAuthorization` | May the user log on to this machine? |
| `IPluginAuthenticationGateway` | Prepare the logon: create or update the local account, groups, ... |
| `IPluginEventNotifications` | React to session events (logon, logoff, lock, ...) |
| `IPluginChangePassword` | Change the password (Ctrl+Alt+Del, *Change a password*) |
| `IPluginConfiguration` | Show a configuration dialog |
| `IStatefulPlugin` | Keep state over the stages of one logon |
| `IPluginLogoffRequestAddTime` | *(new)* Ask for time to finish logoff work, block logons meanwhile |

Every plugin must be **enabled per stage** in the configuration tool. A plugin
that is installed but not enabled does nothing. See [Plugins](../plugins/README.md)
and [Writing a plugin](../development/plugins.md).

## Settings

All settings are stored in the registry, in `HKLM\SOFTWARE\pGina3` (global) and
`HKLM\SOFTWARE\pGina3\Plugins\{plugin GUID}` (per plugin). Passwords are
stored encrypted with DPAPI (machine scope). See [Configuration](configuration.md).
