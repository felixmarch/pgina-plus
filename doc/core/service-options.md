[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](../plugins/README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# Service options *(new in pGina Plus)*

These options are on the **Advanced** tab of the configuration tool. All are off
by default.

## E-mail notification

pGina Plus can send an e-mail when a plugin throws an unexpected exception, when
the logon processing fails internally, and for some plugin events (for example
pgSMB2 profile problems, temporary profiles).

| Field | Setting | Notes |
|---|---|---|
| Recipients | `notify_email` | Space separated. Empty = notifications disabled |
| SMTP servers | `notify_smtp` | `host` or `host:port`, space separated, tried in order. Default port 465. Empty = disabled |
| SMTP username / password | `notify_user`, `notify_pass` | Password stored encrypted |
| Use SSL | `notify_ssl` | |
| Try the credentials of the logging on user first | `notify_cred` | For SMTP servers that accept the users' own accounts |

The mail contains the message, the last 60 entries of the *System* and
*Application* event logs and the last lines of the pGina log. Mails are sent in the
background, so a slow SMTP server never delays a logon. The SMTP server's
certificate is validated normally. (The fork disabled TLS certificate validation
for the whole service; pGina Plus does not.)

For SMTP servers that require TLS 1.2 or 1.3, enable
[modern TLS](security-maintenance.md#modern-tls).

> The pGina log can contain user names. Send notifications only to administrators.

## Shutdown delay

Setting: **Delay the shutdown while plugins finish their logoff work**
(`PreshutdownTimeoutMinutes`, minutes, `0` = off). It takes effect when the
service starts.

Some plugins need time after a logoff. For example, [pgSMB2](../plugins/pgsmb2.md)
compresses and uploads the profile, and [scripting](../plugins/scripting.md) runs
logoff scripts. When a user logs off and Windows shuts down right away, Windows
normally stops services after a short time. With this option the service registers
for the *preshutdown* notification (Windows Vista and later) and holds the shutdown
until those plugins are finished, or until the configured number of minutes has
passed. Then it stops cleanly.

Recommended when using pgSMB2: 30 to 60 minutes.

Independently of this option, a user cannot log on again while one of these
plugins is still busy with their previous logoff. The logon is rejected with
"The logoff of user ... is still being processed".

## NTP servers

Setting: `ntpservers` (space separated). Used by plugins that need a reliable time
source, currently [pgSMB2](../plugins/pgsmb2.md).

## More options *(new in 1.1.0)*

[Log rotation](security-maintenance.md#log-rotation),
[automatic service restart](security-maintenance.md#automatic-service-restart) and
[audit events](security-maintenance.md#audit-events) are on the
*Security & Maintenance* tab.
