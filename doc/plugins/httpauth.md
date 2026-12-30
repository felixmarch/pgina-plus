[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# HttpAuth plugin *(new)*

GUID `C4FF794F-5843-4BEF-90BA-B5E4E488C662` · Stages: authentication, gateway,
change password · Author: Václav Klecanda (from the pGina fork)

Leaves the decision to a web service that you write in any language. See also
[`Plugins/Contrib/HttpAuth/README.md`](../../Plugins/Contrib/HttpAuth/README.md).

## Protocol

**Logon:** `POST <login server URL>` with `Content-Type: application/json`:

```json
{"username":"gandalf","password":"secret"}
```

* **HTTP 200**: the body has 5 lines:
  1. reason why the user can't log on; **empty line = may log on**
  2. user name
  3. full name
  4. e-mail
  5. groups, separated by `;`
* **HTTP 400**: the body's first line is the error message shown to the user.

```

gandalf
Gandalf The Grey
g@ndalf.shire
administrators;lecturers;wizards
```

**Gateway:** the user is added to the returned groups (Local Machine creates the
local groups / memberships).

**Change password:** the old password is checked against the local account, then
the service gets `{"username":...,"password":<new>,"old":<old>}`.

## Login server URL

Resolved in this order:

1. environment variable `PGINALOGINSERVER` (system environment),
2. the **Loginserver** setting, if you changed it from the default,
3. DNS TXT record `pginaloginserver`,
4. default `https://pginaloginserver/login`.

*Changed in pGina Plus:* in the fork, a DNS answer overrode the configured URL and
was written to the registry. A spoofed DNS answer could therefore redirect all
logons. Now a configured URL always wins and nothing is stored. Use **HTTPS**.

*Also fixed:* JSON escaping of user name and password, the old password in the
change request, thread safety, and honoring the "can't log on" line.

## TLS and offline logon *(new in 1.1.0)*

* For servers that require TLS 1.2 or 1.3, enable
  [modern TLS](../core/security-maintenance.md#modern-tls).
* The plugin supports [offline logon](../core/offline-logon.md). Network errors,
  timeouts (the request timeout is 2 seconds) and HTTP 502, 503 and 504 count as
  an unreachable server. Use another status, such as 400 or 403, to reject a user.
