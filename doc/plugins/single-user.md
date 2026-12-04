[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# Single User plugin

GUID `81F8034E-E278-4754-B10C-7066656DE5B7` · Stage: gateway

Logs every authenticated user on to **one** Windows account. Typical use: kiosks
and classrooms, where users authenticate personally (LDAP, MySQL, ...) but share a
prepared Windows account.

| Setting | Meaning |
|---|---|
| Username, Domain, Password | The shared account. The password is stored encrypted |
| Only substitute if any / all of the following plugins have successfully authenticated | Restrict the mapping to users authenticated by certain plugins |

If the shared account is already logged on, a new logon is denied (*"there is
currently another user logged on"*); unlocking the session still works.

Combine with [Session Limit](session-limit.md) to log users off after a time.
For different shared accounts per LDAP group, see
[Single User Switcher](single-user-switcher.md).
