[Home](README.md) · [Download](download.md) · [Documentation](documentation.md) · [Plugins](plugins/README.md) · [FAQ](faq.md) · [Development](development/README.md) · [Support](support.md) · [Thanks](thanks.md)

---

# pGina plus

**Open source Windows authentication**

pGina plus is a pluggable, open source replacement for the Windows logon
(a Credential Provider for Windows 7 and later; Windows 10/11 recommended).
It lets Windows users log on with accounts that are kept somewhere else, such as an
LDAP or Active Directory server, a MySQL database, a RADIUS, Kerberos, SSH, HTTP or
mail server. Local Windows accounts are created and maintained automatically.
Plugins are written in managed code (.NET) and handle authentication,
authorization, account management and logon-time actions.

pGina plus 1.0.0 is based on the original
[pGina](https://github.com/pgina/pgina) 3.2.4.1 and adds the features of the
[pGina fork](https://github.com/MutonUfoAI/pgina) 3.9.9.x. The original's
stability and compatibility come first:

* **Drop-in replacement for pGina 3.x.** It installs into the same folder, uses the
  same service, the same settings (`HKLM\SOFTWARE\pGina3`) and the same plugin API.
  Plugins written for pGina 3.x work without changes.
* **Every new feature is opt-in.** Until you enable something, pGina plus behaves
  like pGina 3.2.4.1.

## What's new compared to pGina 3.2.4.1

* **New plugins:** [Kerberos](plugins/kerberos.md), [MultiEmail](plugins/multi-email.md),
  [HttpAuth](plugins/httpauth.md), [SSHAuth](plugins/sshauth.md),
  [scripting](plugins/scripting.md) and [pgSMB2](plugins/pgsmb2.md) (roaming
  profiles in WIM images on an SMB share).
* **Windows accounts** (optional): domain accounts can log on through pGina plus
  without running the plugins, and so can local accounts that pGina did not create.
  See [Windows accounts](core/windows-accounts.md).
* **Last user name** (optional): the logon screen remembers the last user name.
* **E-mail notification** of errors, and a **shutdown delay** so plugins can finish
  their logoff work, for example uploading a profile. See [Service options](core/service-options.md).
* **LDAP plugin:** Active Directory password change, more hash methods, an
  attribute converter, certificate host name verification, and no BouncyCastle
  dependency. See [LDAP](plugins/ldap.md).
* **Local Machine plugin:** roaming profile, home directory, logon script and
  profile quota from plugin data. See [Local Machine](plugins/local-machine.md).
* Empty passwords, and several bug fixes in the merged code.

The complete list, with what was deliberately *not* taken from the fork, is in
[FORK-MERGE.md](../FORK-MERGE.md). The version history is in the
[CHANGELOG](../CHANGELOG.md).

## Where to go next

| I want to ... | Read |
|---|---|
| install pGina plus | [Download](download.md) and [Installation](install.md) |
| understand how a logon works | [Architecture](core/architecture.md), [Logon process](core/logon-process.md) |
| configure it | [Configuration](core/configuration.md) |
| choose and configure plugins | [Plugins](plugins/README.md) |
| build it or write a plugin | [Development](development/README.md) |
| report a problem | [Support](support.md) |

pGina plus is free software under the BSD 3-clause [license](../LICENSE).
