[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# Single User Switcher plugin

GUID `7231F5C3-EA88-4790-8733-65A904CBD967` · Stage: gateway · Author: HubAgro

An extension of [Single User](single-user.md): instead of one shared account it
chooses the account by **LDAP group**.

* **Default session:** user name, domain and password used when no rule matches.
* **Alternative sessions:** *if member of LDAP group X, open the session with user
  name Y and password Z*.
* *Only substitute if any / all of the following plugins have successfully
  authenticated*, as in Single User.

Uses the LDAP server settings of the LDAP plugin for the group lookup.
