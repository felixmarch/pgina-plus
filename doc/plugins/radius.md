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

## Security and groups *(new in 1.1.0)*

The **Security and groups...** button at the bottom of the plugin settings opens
these options. Both are off by default and apply to authentication only.

### Message-Authenticator

The BlastRADIUS attack (CVE-2024-3596) lets an attacker on the network path turn
a rejection into an acceptance. The Message-Authenticator attribute (RFC 3579)
prevents this when both sides require it.

| `MessageAuthenticator` | Behavior |
|---|---|
| `Off` (default) | Unchanged behavior |
| `Send` | Every Access-Request carries a Message-Authenticator as its first attribute. A response with an invalid attribute is rejected. A response without it is accepted and a warning is logged |
| `Require` | Like `Send`, and a response without the attribute is rejected |

**Only `Require` protects against the attack.** To roll it out:

1. Set the mode to `Send` and test a successful and a failed logon.
2. If the log shows `The response from ... has no Message-Authenticator.`,
   update the server or configure it to send the attribute in all responses.
   See your RADIUS server's guidance for CVE-2024-3596.
3. Switch to `Require`, and have the server require the attribute from this
   client too.

A rejected response fails the logon immediately. The user sees "Unexpected error
while trying to authenticate."; the reason is in the log.

### Groups from reply attributes

**Map attributes of the RADIUS reply to local groups** (`GroupMapping`) adds
groups to the user after a successful authentication. The
[Local Machine](local-machine.md) gateway then applies them.

Rules (`GroupMappingRules`), one per line:

```
attribute=value -> group1, group2
```

Examples:

```
Filter-Id=admins -> Administrators, Users
Class=staff-* -> Staff
Service-Type=6 -> Administrators
Filter-Id=* -> %v
vendor:9:1=shell:priv-lvl=15 -> Administrators
```

| Part | Syntax |
|---|---|
| Attribute | `Filter-Id`, `Class`, `Reply-Message`, `Service-Type`, `Tunnel-Private-Group-Id`, `User-Name`, any attribute number from 1 to 255, or `vendor:<vendor id>:<type>` for vendor-specific attributes |
| Value | Compared without regard to case. `*` matches any text, `?` one character |
| Groups | One or more names separated by commas. `%v` inserts the attribute value |

* All matching rules apply, and every occurrence of a repeated attribute is
  checked.
* Numeric attributes such as `Service-Type` are compared as decimal numbers
  (`6` = Administrative-User). The tag of `Tunnel-Private-Group-Id` is ignored.
  Vendor-specific values are read as text.
* Use `%v` only if you control every value the server can return: with
  `Filter-Id=* -> %v`, the value `Administrators` grants administrator rights.
* The mapping only adds groups. To restrict access by group, have the RADIUS
  server reject other users.

## Offline logon

The plugin supports [offline logon](../core/offline-logon.md). Mapped groups are
restored; a Session-Timeout or WISPr termination time from the server is not.
