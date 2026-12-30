[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# MultiEmail plugin *(new)*

GUID `85F2FF31-0B1D-4D01-A462-635059343FE3` · Stage: authentication ·
Author: Manuel Pérez Ayala (from the pGina fork)

Like the [Email](email-auth.md) plugin, but with a **list of mail servers**. The
user is authenticated if **any** of them accepts the user name and password.

For every server (*New* / *Delete* in the configuration):

| Field | Meaning |
|---|---|
| Protocol | POP3 or IMAP |
| Server, Port | |
| Use SSL | |
| Append Domain to Username, Domain | Log on as `user@domain`. A `DOMAIN\` prefix typed by the user is removed |
| Timeout | Milliseconds |

*New in 1.1.0:* enable [modern TLS](../core/security-maintenance.md#modern-tls)
for mail servers that require TLS 1.2 or 1.3. [Offline logon](../core/offline-logon.md)
is used only if none of the servers can be reached.
