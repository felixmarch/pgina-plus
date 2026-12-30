[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](../plugins/README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# Change password

When a user presses **Ctrl+Alt+Del → Change a password** and selects the pGina
plus tile, the credential provider shows *old password*, *new password* and
*confirm*. pGina Plus then:

1. checks that the new password and the confirmation are equal (empty fields are
   allowed and compared as empty strings),
2. sends user name, old and new password to the service,
3. runs every plugin enabled for **Change Password**, in the order set on the
   *Plugin Order* tab,
4. reports success if **at least one plugin succeeded**, with that plugin's
   message, or otherwise the message of the last plugin that failed.

pGina Plus handles the change completely; Windows does not process it again.

## Plugins that support it

| Plugin | What it changes |
|---|---|
| [Local Machine](../plugins/local-machine.md) | The password of the local account |
| [LDAP](../plugins/ldap.md#change-password-tab) | Configured LDAP attributes (hashed), an **Active Directory** password *(new)*, or the [RFC 3062 Password Modify operation](../plugins/ldap.md#password-modify-operation-rfc-3062) *(1.1.0)* |
| [HttpAuth](../plugins/httpauth.md) | Sends the change to the HTTP endpoint *(new)* |
| [scripting](../plugins/scripting.md) | Runs scripts, for example to update other systems *(new)* |
| [Sample](../plugins/sample.md) | Demonstration |

A typical LDAP setup enables **LDAP** and **Local Machine** for Change Password,
so that the directory and the local account stay in sync.

*New in 1.1.0:* a successful change deletes the user's cached credentials for
[offline logon](offline-logon.md). [Audit events](security-maintenance.md#audit-events)
can record every change attempt.
