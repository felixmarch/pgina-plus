[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# Email plugin

GUID `EC3221A6-621F-44CE-B77B-E074298D6B4E` · Stage: authentication

Authenticates the user by logging on to a POP3 or IMAP mail server with the user
name and password.

| Setting | Meaning |
|---|---|
| Server, Port | Mail server. Empty port = protocol default |
| Protocol | POP3 *(default now POP3, was empty)* or IMAP |
| Use SSL | Default on |
| Append domain to username, Domain | Log on as `user@domain` |
| Network timeout | Milliseconds (10000) |

For several mail servers use [MultiEmail](multi-email.md).

*New in 1.1.0:* enable [modern TLS](../core/security-maintenance.md#modern-tls)
for mail servers that require TLS 1.2 or 1.3. The plugin also supports
[offline logon](../core/offline-logon.md).
