[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# Username Modification plugin

GUID `98477B3A-830D-4BEE-B270-2D7435275F9C` · Stages: authentication,
authorization, gateway · Author: Evan Horne

Changes the user name, or checks it, before or between the other plugins. Each rule
belongs to a stage, so you can, for example, add a domain before LDAP
authentication and remove it again before the Local Machine gateway. Put the plugin
first in the plugin order of the stage.

| Rule | Effect |
|---|---|
| Append | Add text at the end |
| Prepend | Add text at the beginning |
| Truncate | Cut to a maximum number of characters (Windows local accounts: 20) |
| Replace | Replace each of the given characters with a string |
| Regex replace | Replace regular expression matches |
| Match (regex) | Only allow user names that match; otherwise the stage fails |

Use *Use original username to unlock computer* (General tab) if users should
unlock with the name they typed.
