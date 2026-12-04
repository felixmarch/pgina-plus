[Home](README.md) · [Download](download.md) · [Documentation](documentation.md) · [Plugins](plugins/README.md) · [FAQ](faq.md) · [Development](development/README.md) · [Support](support.md) · [Thanks](thanks.md)

---

# FAQ

### What is the difference between pGina plus, pGina and the pGina fork?

pGina plus 1.0.0 = the original pGina 3.2.4.1 (stability, compatibility, plugin
API) + the features of the pGina fork 3.9.9.x, ported so that nothing changes until
you enable it. See [FORK-MERGE.md](../FORK-MERGE.md).

### Do my pGina 3.x plugins and settings still work?

Yes. The plugin API is unchanged (assembly version 3.2.4.1, nothing removed), the
settings stay in `HKLM\SOFTWARE\pGina3`, and the plugin folders are the same.

### Why does the version show 1.0.0 but the DLLs say 3.2.4.1?

1.0.0 is the product version of pGina plus. 3.2.4.1 is the plugin API (.NET
assembly) version; keeping it means plugins built for pGina 3.x keep working.
See [Download](download.md#versions).

### I can't log on any more

* Wait for the pGina service to start; the tile shows its status.
* Use another credential provider (*Other user* / *Sign-in options*) if you did not
  disable the Microsoft one.
* Boot into **Safe Mode**: third-party credential providers are not loaded, and
  you can log on as a local administrator.
* Disable the pGina plus credential provider: in Safe Mode with the configuration
  tool (General tab, *Credential Provider/GINA Status*), or from an administrator
  prompt in the installation folder (`--mode enable` turns it on again):

  ```
  pGina.CredentialProvider.Registration.exe --mode disable
  ```

  or uninstall pGina plus from Safe Mode.
* Keep a local administrator account that works without the plugins, for example
  with [*Skip plugins for local accounts*](core/windows-accounts.md#local-accounts-not-created-by-pgina)
  or Local Machine authentication.

### The logon fails with "No plugin is enabled for authentication"

Tick at least one plugin for *Authentication* on the Plugin Selection tab.

### The logon succeeds in the plugins but Windows says the user name or password is wrong

The final account does not exist or has another password. Usually the **Local
Machine plugin is not enabled for the gateway stage**. Check the final user name,
domain and password on the *Simulation* tab.

### Users get "The logoff of user ... is still being processed"

A plugin like pgSMB2 or scripting is still busy with the user's previous logoff
(for example uploading the profile). Wait a moment.

### LDAP over SSL stopped working after I enabled the certificate host name check

The LDAP host is configured with a name or IP address that is not in the server
certificate. Use a name from the certificate (see the log for the certificate's
subject), or disable the check on the LDAP plugin's *Advanced* tab.

### Domain users get locked out in AD

With *domain logon* enabled, a plain user name is first tried against AD. Users
who also exist in another source (LDAP, ...) with a different password then cause
bad password counts in AD. Enable *PreferLocalAuthentication* or let users type
`DOMAIN\user`. See [Windows accounts](core/windows-accounts.md).

### Where are the logs?

`C:\Program Files\pGina\log\pGina.Service.ServiceHost_log.txt`. See [Tools and logs](core/tools.md).

### Does pGina plus work with Remote Desktop?

Yes, see [Remote Desktop, UAC and "Run as"](core/rdp-uac.md) (NLA needs attention).

### Is Windows 11 supported?

The credential provider uses the documented Windows 7+ interfaces, which Windows
10 and 11 still provide. Test your setup, especially with Windows Hello, fast
startup and *Require Ctrl+Alt+Del* policies.
