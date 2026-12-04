[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# LogonScript from LDAP plugin

GUID `A26FEFFF-1753-4E81-9782-12D3C779ABEA` · Stages: gateway, notification ·
Author: HubAgro

Reads the name of a logon script from an LDAP attribute of the user and runs the
script from a share at logon.

| Setting | Default |
|---|---|
| Attribute | `attribute_name` |
| Server (script share) | `\\example\netlogon` |
| Domain | |

This plugin is in the source tree (`Plugins/Contrib/GetLogonScriptFromLDAP`) but is
**not built into the installer**. In most setups the LDAP
[attribute converter](ldap.md#attribute-converter) (`LoginScript`) with the
[Local Machine](local-machine.md#notification-new-optional) notification stage, or
the [scripting](scripting.md) plugin, does the same job.
