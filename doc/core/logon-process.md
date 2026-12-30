[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](../plugins/README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# Logon process

```mermaid
flowchart TD
    R[Logon request from the credential provider] --> L{"A plugin still finishing the<br/>logoff of this user?"}
    L -- yes --> X1["Rejected: please wait and try again"]
    L -- no --> W{"Windows account handling enabled?<br/>(optional, see Windows accounts)"}
    W -- "handled: domain account or<br/>local account not created by pGina" --> V["Verified by Windows,<br/>plugins are not run"]
    W -- no --> A[Authentication stage]
    A -- "no plugin succeeded" --> X2[Logon denied]
    A -- "at least one plugin succeeded" --> Z[Authorization stage]
    Z -- "a plugin denied" --> X3[Logon denied]
    Z -- "all plugins allowed" --> G[Gateway stage]
    G -- "a plugin failed" --> X4[Logon denied]
    G -- "all plugins succeeded" --> OK["Final user name, domain and password<br/>returned to Windows"]
    OK --> N["Windows logs on.<br/>Session events go to the notification plugins"]
```

Plugins run in the order set on the **Plugin Order** tab of the
[configuration tool](configuration.md).

## Stages

### Authentication: *is the user who he claims to be?*

All enabled authentication plugins run, in order. The stage **succeeds if at
least one plugin succeeds**. If none succeeds, the user sees the message of the
last plugin that failed. If no plugin is enabled for authentication, the logon
fails with "No plugin is enabled for authentication".

Typical authentication plugins: [Local Machine](../plugins/local-machine.md),
[LDAP](../plugins/ldap.md), [MySQL](../plugins/mysql-auth.md),
[RADIUS](../plugins/radius.md), [Kerberos](../plugins/kerberos.md),
[HttpAuth](../plugins/httpauth.md), [SSHAuth](../plugins/sshauth.md),
[Email](../plugins/email-auth.md), [MultiEmail](../plugins/multi-email.md).

### Authorization: *may the user log on here?*

All enabled authorization plugins run, in order. **Every plugin must allow** the
logon: the first plugin that denies it stops the stage. Examples: LDAP or MySQL
group rules, Local Machine group membership.

### Gateway: *prepare the account*

All enabled gateway plugins run, in order, and **every one must succeed**. This is
where the local Windows account is prepared. The [Local Machine](../plugins/local-machine.md)
plugin creates or updates it, sets the password and syncs the groups. Other
plugins add groups (LDAP, MySQL), map the user to a shared account
([Single User](../plugins/single-user.md)) or download the roaming profile
([pgSMB2](../plugins/pgsmb2.md)).

> In nearly every setup the **Local Machine plugin must be enabled for the gateway
> stage**, otherwise there is no local account for Windows to log on to (unless
> you log on to domain accounts).

### Notification: *react to session events*

When Windows reports a session event, every plugin enabled for notification is
called. Events include logon, logoff, lock, unlock, and remote connect and
disconnect. For a session that was logged on through pGina Plus, the plugin also
gets the properties of that logon (user information, results of the stages).
Examples: [MySQL Logger](../plugins/mysql-logger.md),
[Session Limit](../plugins/session-limit.md), [Drive Mapper](../plugins/drive-mapper.md),
[scripting](../plugins/scripting.md), [pgSMB2](../plugins/pgsmb2.md).

## Offline logon and auditing *(new in 1.1.0)*

With the optional [offline logon](offline-logon.md), cached credentials can stand
in for a plugin whose server is unreachable. The plugins still run first.

With the optional [audit events](security-maintenance.md#audit-events), the
result of every logon is written to the Windows event log.

## User information

All plugins of one logon share a *UserInformation* object: user name, password,
domain, groups, full name, description and SID. pGina Plus also adds e-mail,
logon script, profile/home settings and script settings. A plugin can read what
an earlier plugin wrote. For example, the [LDAP attribute converter](../plugins/ldap.md#attribute-converter)
fills in `Email` or `usri4_profile`, and the Local Machine plugin then applies them
to the local account.

## Unlock

When a locked workstation is unlocked, the credential provider sends an *unlock*
request and the plugins run again, so for example a changed LDAP password is
synced to the local account. With *Use original username to unlock computer*
(General tab), the user can unlock with the name typed at logon, even if a plugin
changed it (for example Single User or Username Modification).

## Remote Desktop and CredUI

See [Remote Desktop, UAC and "Run as"](rdp-uac.md).
