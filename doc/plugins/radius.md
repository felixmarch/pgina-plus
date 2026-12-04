[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# RADIUS plugin

GUID `350047A0-2D0B-4E24-9F99-16CD18D6B142` · Stages: authentication,
notification (accounting) · Authors: Evan Horne (Oooska), Holger Weiß

## Server settings

| Setting | Meaning |
|---|---|
| Server(s) | One or more RADIUS servers, tried in order |
| Authentication port / Accounting port | 1812 / 1813 |
| Shared secret | Stored encrypted |
| Timeout, Retry | 2.5 s, 3 times |

## Authentication (enable for the *Authentication* stage)

* Send NAS-IP-Address (IP address suggestion supports regular expressions, to pick
  the right network card), NAS-Identifier (default `%computername`),
  Called-Station-ID (default `%macaddr`).
* **Enable Session Timeout:** log the user off when the Session-Timeout returned by
  the server expires.
* **WISPr Session Terminate Time:** log the user off at the time returned by the server.

## Accounting (enable for the *Notification* stage)

* Start/stop accounting at logon/logoff, optional interim updates every *n* seconds
  (default 900).
* Perform accounting for non-RADIUS users, use the modified user name for accounting.
