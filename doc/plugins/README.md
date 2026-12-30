[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# Plugins

Plugins do the actual work of pGina Plus. Each plugin is enabled per stage on the
*Plugin Selection* tab of the [configuration tool](../core/configuration.md), and
the order is set on the *Plugin Order* tab. Stages: **Ae** authentication,
**Ao** authorization, **Gw** gateway, **N** notification, **CP** change password.

## Core plugins (`Plugins\Core`)

| Plugin | Stages | Purpose | GUID |
|---|---|---|---|
| [Local Machine](local-machine.md) | Ae Ao Gw N CP | Local accounts: authenticate against them, create and sync them | `12FA152D-A2E3-4C8D-9535-5DCD49DFCB6D` |
| [LDAP](ldap.md) | Ae Ao Gw CP | LDAP / Active Directory authentication, group rules, password change | `0F52390B-C781-43AE-BD62-553C77FA4CF7` |
| [MySQL](mysql-auth.md) | Ae Ao Gw | User database in MySQL | `A89DF410-53CA-4FE1-A6CA-4479B841CA19` |
| [MySQL Logger](mysql-logger.md) | N | Log logons/sessions to MySQL | `B68CF064-9299-4765-AC08-ACB49F93F892` |
| [Single User](single-user.md) | Gw | Map all users to one Windows account | `81F8034E-E278-4754-B10C-7066656DE5B7` |
| [Session Limit](session-limit.md) | N | Log off sessions after a time limit | `D73131D7-7AF2-47BB-BBF4-4F8583B44962` |
| [Drive Mapper](drive-mapper.md) | N | Map network drives at logon | `534EAABF-AB1F-4B0E-9B28-DC77F3494A78` |
| [Sample](sample.md) | Ae CP | Example for developers | `16FC47C0-F17B-4D99-A820-EDBF0B0C764A` |

## Contributed plugins (`Plugins\Contrib`)

| Plugin | Stages | Purpose | GUID |
|---|---|---|---|
| [Email](email-auth.md) | Ae | Authenticate against a POP3/IMAP server | `EC3221A6-621F-44CE-B77B-E074298D6B4E` |
| [MultiEmail](multi-email.md) *(new)* | Ae | Authenticate against several POP3/IMAP servers | `85F2FF31-0B1D-4D01-A462-635059343FE3` |
| [RADIUS](radius.md) | Ae N | RADIUS authentication and accounting | `350047A0-2D0B-4E24-9F99-16CD18D6B142` |
| [Kerberos](kerberos.md) *(new)* | Ae | Authenticate against a Kerberos realm | `16E22B15-4116-4FA4-9BB2-57D54BF61A43` |
| [HttpAuth](httpauth.md) *(new)* | Ae Gw CP | Authenticate against an HTTP(S) service | `C4FF794F-5843-4BEF-90BA-B5E4E488C662` |
| [SSHAuth](sshauth.md) *(new)* | Ae | Authenticate against an SSH server | `CC35057C-ACA8-499C-B127-AE4CF978F238` |
| [Username Modification](username-mod.md) | Ae Ao Gw | Rewrite or check user names | `98477B3A-830D-4BEE-B270-2D7435275F9C` |
| [Single User Switcher](single-user-switcher.md) | Gw | Single User with different accounts per LDAP group | `7231F5C3-EA88-4790-8733-65A904CBD967` |
| [scripting](scripting.md) *(new)* | Ae Ao Gw N CP | Run your own scripts in every stage | `EA94CEBF-6ED1-454A-B333-81C4FAD61FA4` |
| [pgSMB2](pgsmb2.md) *(new)* | Gw N | Roaming profiles as WIM images on an SMB share | `10C41590-07F9-4FF2-B77B-E51E7A51206F` |
| [LogonScript from LDAP](logonscript-from-ldap.md) | Gw N | Run a logon script named in LDAP (source only, not installed) | `A26FEFFF-1753-4E81-9782-12D3C779ABEA` |

## Optional features of 1.1.0

Several plugins have additional options, all off by default, behind a button at
the bottom of their settings or on an extra tab. The
[overview](../core/security-maintenance.md#overview) lists them. LDAP, MySQL,
RADIUS, SSHAuth, HttpAuth, Kerberos, Email and MultiEmail also support
[offline logon](../core/offline-logon.md).

## Typical setups

**Users in LDAP, local accounts created automatically**

| Stage | Plugins |
|---|---|
| Authentication | LDAP (and Local Machine, for local administrators) |
| Authorization | LDAP (group rules) |
| Gateway | LDAP (group → local group rules), Local Machine |
| Change password | LDAP, Local Machine |

Optional: the LDAP [attribute converter](ldap.md#attribute-converter) provides
home directory, roaming profile and logon script, and Local Machine (notification
stage) applies them.

**Users in Active Directory, machine not joined to the domain:** as above, with
the LDAP plugin pointed at AD and the *Active Directory password* method for
password changes. **Machine joined to the domain:** consider
[domain logon](../core/windows-accounts.md#domain-accounts).

**Kiosk / classroom with one shared account:** an authentication plugin (LDAP,
MySQL, RADIUS, ...), plus Single User (gateway) and Session Limit (notification).

**Roaming profiles without Windows roaming profiles:** LDAP or another
authentication plugin, Local Machine (gateway), pgSMB2 (gateway + notification),
and a [shutdown delay](../core/service-options.md#shutdown-delay).
