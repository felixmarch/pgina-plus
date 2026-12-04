[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# LDAP plugin

GUID `0F52390B-C781-43AE-BD62-553C77FA4CF7` · Stages: authentication,
authorization, gateway, change password

Authenticates users against an LDAP server (OpenLDAP, 389 DS, Active Directory,
...), decides about authorization with group rules, adds users to local groups,
and changes LDAP / Active Directory passwords. *New in pGina plus:* an attribute
converter, more password methods, AD password change, certificate host name
verification, and no BouncyCastle dependency.

## General tab: LDAP server

| Setting | Meaning |
|---|---|
| LDAP Host(s) (`LdapHost`) | One or more servers, space separated, used as fail-over |
| LDAP Port (`LdapPort`) | 389, or 636 for SSL |
| Encryption (`EncryptionMethod`) | No encryption, SSL (ldaps://), StartTLS |
| Validate Server Certificate (`RequireCert`) | Verify the server certificate |
| SSL Certificate File (`ServerCertFile`) | Accept exactly this certificate. Empty = validate against the Windows certificate store |
| Timeout (`LdapTimeout`) | Seconds |
| Search DN / Search Password (`SearchDN`, `SearchPW`) | Account for searches. Empty = anonymous |
| Use authentication bind for authorization and gateway searches (`UseAuthBindForAuthzAndGateway`) | Search as the user who just logged on |
| Dereference aliases (`Dereference`) | |
| Group DN Pattern, Member Attribute (`GroupDnPattern`, `GroupMemberAttrib`) | How group membership is found, for example `cn=%g,ou=Group,dc=example,dc=com` and `memberUid` / `member` / `uniqueMember` |
| Gid Attribute, Gid Attribute in User | For POSIX primary groups (optional) |

## Authentication tab

* **User DN Pattern** (`DnPattern`), for example `uid=%u,ou=People,dc=example,dc=com`, or
* **Search for DN** (`DoSearch`) with **Search Filter** (for example `(uid=%u)` or
  `(sAMAccountName=%u)`) and **Search Context(s)**.
* **Allow Empty Passwords** (`AllowEmptyPasswords`): off by default, because many
  LDAP servers accept an empty password as an anonymous bind.

The plugin authenticates by binding as the user.

## Authorization tab

An ordered list of rules: *if member of / not member of / always → allow / deny*.
The first matching rule decides.

* **Authorize all authenticated users** (`AuthzApplyToAllUsers`): also apply the rules
  to users authenticated by other plugins.
* **Deny when LDAP authentication fails** (`AuthzRequireAuth`).
* **Allow when server is unreachable** (`AuthzAllowOnError`).

## Gateway tab

Rules *if member of / not member of / always → add to local group*. The Local
Machine gateway then adds the user to these groups.

## Change Password tab

A list of attributes to set when the user changes the password, each with a
method:

| Method | Value written |
|---|---|
| Plain Text | the password |
| SHA1, SSHA1 (salted) | `{SHA}...`, `{SSHA}...` |
| MD5, SMD5 *(new)* | `{MD5}...`, `{SMD5}...` |
| SHA256/384/512 and salted *(new)* | `{SHA256}...`, `{SSHA256}...`, ... |
| NT Hash | `sambaNTPassword` (MD4, hex) |
| LM Hash *(new, insecure)* | `sambaLMPassword` |
| Timestamp: seconds since 1970 *(new)* | e.g. `sambaPwdLastSet` |
| Timestamp: days since 1970 *(new)* | e.g. `shadowLastChange` |
| Timestamp: 100 ns ticks since 1601 *(new)* | e.g. `pwdLastSet` style values |
| **Active Directory password** *(new)* | Changes the AD password of the user with `NetUserChangePassword` on the configured hosts. The attribute name is ignored |

The old password is verified with an LDAP bind first. Existing configurations keep
working; the stored method numbers did not change.

## Advanced tab *(new)*

### Certificate host name verification

**Verify that the server certificate was issued for the LDAP host name**
(`VerifyCertHostname`). Applies with SSL/StartTLS, *Validate Server Certificate*,
and no certificate file. The host name used to connect must match the
certificate's subject alternative names (DNS name or IP address, wildcards
`*.example.com` match one label) or its CN. Without this check, any certificate
from a trusted CA is accepted, so a man in the middle with a certificate for
another host could intercept the logons.

* **New installations:** enabled.
* **Upgrades from pGina 3.x:** disabled (old behavior) until you enable it, because
  connections by IP address or alias that are not in the certificate would fail.
  The log warns while it is disabled.

### Attribute converter

Copies attributes of the user's LDAP entry into the user information after a
successful LDAP authentication, so other plugins can use them:

| Property | Used by |
|---|---|
| `Fullname`, `Email` | Local Machine (full name), notifications |
| `LoginScript` | Local Machine (notification stage), pgSMB2 |
| `usri4_profile`, `usri4_home_dir`, `usri4_home_dir_drive`, `usri4_max_storage` | Local Machine, pgSMB2 |
| `pgSMB_Filename`, `pgSMB_SMBshare` | pgSMB2 |
| `script_authe_sys`, `script_autho_sys`, `script_gateway_sys`, `script_notification_sys`, `script_notification_usr`, `script_changepwd_sys`, `script_changepwd_usr` | scripting |

Example: `Email` ← `mail`, `usri4_profile` ← `profilePath`, `LoginScript` ← `scriptPath`.
Only these properties can be set.

## Notes

* The plugin no longer needs `BouncyCastle.Crypto.dll`; hashes are computed with
  .NET (MD4 for the NT hash is built in). Existing hash values are identical.
