[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](../plugins/README.md) · [FAQ](../faq.md) · [Development](README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# Writing a plugin

A plugin is a .NET Framework 4.0 class library. pGina Plus loads every DLL in the
plugin folders and creates every public class that implements `IPluginBase`.

## Project setup

1. Create a *Class Library (.NET Framework 4.0)*. Name the assembly
   `pGina.Plugin.<Name>.dll` (convention).
2. Reference `pGina.Shared.dll`, `Abstractions.dll` and `log4net.dll` from
   `Plugins\SDK`. Set *Copy Local* to false; they are already loaded by the service.
3. Copy the built DLL to `Plugins\Contrib` (or a subfolder) of the installation,
   restart the service, then enable the plugin in the configuration tool.

The [Sample plugin](../plugins/sample.md) (`Plugins/Core/Sample`) is a complete
starting point.

## A minimal authentication plugin

```csharp
using System;
using log4net;
using pGina.Shared.Interfaces;
using pGina.Shared.Types;

namespace pGina.Plugin.Hello
{
    public class HelloPlugin : IPluginAuthentication
    {
        private ILog m_logger = LogManager.GetLogger("HelloPlugin");

        // must never change once released: settings are stored under this GUID
        public static readonly Guid PluginUuid = new Guid("{00000000-0000-0000-0000-000000000000}"); // use your own GUID

        public string Name { get { return "Hello"; } }
        public string Description { get { return "Accepts the user 'hello' with password 'world'"; } }
        public string Version { get { return "1.0.0"; } }
        public Guid Uuid { get { return PluginUuid; } }

        public void Starting() { }
        public void Stopping() { }

        public BooleanResult AuthenticateUser(SessionProperties properties)
        {
            UserInformation userInfo = properties.GetTrackedSingle<UserInformation>();
            m_logger.DebugFormat("Authenticating {0}", userInfo.Username);

            if (userInfo.Username == "hello" && userInfo.Password == "world")
                return new BooleanResult() { Success = true };

            return new BooleanResult() { Success = false, Message = "Unknown user or wrong password" };
        }
    }
}
```

## Interfaces

All interfaces are in `pGina.Shared.Interfaces` and extend `IPluginBase`
(`Name`, `Description`, `Version`, `Uuid`, `Starting()`, `Stopping()`).

| Interface | Methods |
|---|---|
| `IPluginAuthentication` | `BooleanResult AuthenticateUser(SessionProperties)` |
| `IPluginAuthorization` | `BooleanResult AuthorizeUser(SessionProperties)` |
| `IPluginAuthenticationGateway` | `BooleanResult AuthenticatedUserGateway(SessionProperties)` |
| `IPluginEventNotifications` | `void SessionChange(SessionChangeDescription, SessionProperties)`. The properties are `null` for sessions not logged on through pGina |
| `IPluginChangePassword` | `BooleanResult ChangePassword(ChangePasswordInfo, ChangePasswordPluginActivityInfo)` |
| `IPluginConfiguration` | `void Configure()`: show your settings dialog |
| `IStatefulPlugin` | `BeginChain(SessionProperties)`, `EndChain(SessionProperties)` around one logon |
| `IPluginLogoffRequestAddTime` *(new)* | `bool LogoffRequestAddTime()`: return true while you still have logoff work. `bool LoginUserRequest(string username)`: return true to reject a logon of that user (logoff still running). Enabled together with the notification stage |

`SessionChange` is called on the service's control thread; do long work
(uploading files, waiting for the session to end) on your own thread, and report
it through `IPluginLogoffRequestAddTime`.

## Session properties and user information

`SessionProperties` carries the state of one logon:

* `GetTrackedSingle<UserInformation>()`: user name, password, domain, groups, ...
  Changes made by a gateway plugin (user name, password, domain) are what Windows
  finally logs on with.
* `GetTrackedSingle<PluginActivityInformation>()`: the results of the plugins that
  already ran, per stage.
* `CREDUI` *(new)*: true for UAC / "Run as" / network credential prompts.

`UserInformation`:

| Property | Notes |
|---|---|
| `Username`, `Password`, `Domain`, `OriginalUsername`, `OriginalPassword`, `Fullname`, `Description`, `SID`, `Groups` | Original properties; may be `null`. `Domain == null` means local |
| `Email`, `LoginScript`, `LocalProfilePath`, `usri4_*`, `pgSMB_*`, `script_*`, `oldPassword` | *New*; never `null` (empty string) |
| `SessionID`, `PasswordEXP`, `PasswordEXPcntr`, `HasSID` | *New* |

Add groups with `userInfo.AddGroup(new GroupInformation() { Name = "Users" })`;
the Local Machine gateway creates the memberships.

## Settings

```csharp
using pGina.Shared.Settings;

static dynamic m_settings = new pGinaDynamicSettings(PluginUuid);  // HKLM\SOFTWARE\pGina3\Plugins\{GUID}

m_settings.SetDefault("Server", "localhost");
m_settings.SetDefaultEncryptedSetting("Secret", "");
string server = m_settings.Server;
string secret = m_settings.GetEncryptedSetting("Secret");
m_settings.Server = "ldap.example.com";
```

Global settings: `pGinaDynamicSettings.GetSettings(pGinaDynamicSettings.pGinaRoot, new[] { "notify_pass" })`.

## Helpers in Abstractions

`Abstractions.WindowsApi.pInvokes` (users, sessions, processes in a session,
profiles, registry hives, network drives, domain membership),
`Abstractions.Windows.Security` (ACLs), `Abstractions.Windows.User` (profiles,
quota), `Abstractions.Windows.Networking` (NTP, notification e-mail) and
`Abstractions.Windows.OsInfo`.

## Logging

Use log4net (`LogManager.GetLogger("YourPlugin")`); the messages go to the pGina
log. **Never log passwords.**

## Rules of thumb

* Don't throw exceptions from the stage methods; return `BooleanResult` with a
  message for the user. (Exceptions are caught and the stage fails.)
* Be fast: the user waits for every authentication, authorization and gateway call.
* Native helper DLLs can live next to your plugin DLL; `DllImport` finds them there.
* Keep the GUID and the registry names stable.
