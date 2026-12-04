[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# Drive Mapper plugin

GUID `534EAABF-AB1F-4B0E-9B28-DC77F3494A78` · Stage: notification

Maps network drives when a user logs on. The drives are mapped in the user's
session (the plugin impersonates the user).

Each map has:

| Field | Meaning |
|---|---|
| Drive | Drive letter, for example `H:` |
| UNC path | For example `\\server\home\%u` (`%u` = user name) |
| Credentials | *Final* (the final user name/password after all plugins), *Original* (as typed by the user), or *Custom* (user name and password given here) |
| Group | Only map for members of this group (empty = everybody) |

Works well together with [Single User](single-user.md): the shared Windows account
maps the personal home drive with the user's own credentials.
