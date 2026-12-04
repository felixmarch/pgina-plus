[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](../plugins/README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# Remote Desktop, UAC and "Run as"

## Remote Desktop (RDP)

pGina Plus works for Remote Desktop logons: the pGina Plus tile is shown in the
remote session's logon screen, and the plugins run as for a local logon.

* **Credentials from the RDP client:** if the client sends credentials, pGina Plus
  uses them and runs the plugins with them.
* **Network Level Authentication (NLA)** checks the credentials *before* the logon
  screen appears, against existing Windows accounts. A user who does not have a
  local account yet (the Local Machine plugin creates it at the first logon) then
  can't connect. Disable NLA on the target machine ("Allow connections only from
  computers running Remote Desktop with Network Level Authentication") for such
  users, or create the accounts first.
* The user must be allowed to log on remotely, for example as a member of
  *Remote Desktop Users*. The Local Machine plugin can add pGina users to that
  group (mandatory groups or group rules).

## UAC and "Run as" (CredUI)

Windows shows credential providers in CredUI dialogs too: UAC elevation prompts,
"Run as different user" and network credential prompts. The pGina Plus tile
appears there and runs the plugins for the entered account (*CredUI* reason). The
resulting credentials are returned to the dialog, not used for a new session.

* To elevate, the account must be a local administrator. Give the right users the
  *Administrators* group through the Local Machine plugin, or with LDAP/MySQL
  gateway rules.
* The pGina Plus tile always appears in these dialogs; the other providers (for
  example the Microsoft password provider) stay available unless you disable them
  for the *CredUI* scenario under *Credential Provider Options → Disable
  Credential Providers*.
