[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](../plugins/README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# Windows accounts *(new in pGina Plus)*

By default **every** logon through the pGina Plus tile runs the plugins, just like
in pGina 3.x. Two optional settings (configuration tool, **Advanced** tab) let
existing Windows accounts log on through the pGina Plus tile **without** running
the plugins, as with the normal Windows logon. They come from the pGina fork.

## Domain accounts

Setting: **Verify domain accounts against Active Directory without running the
plugins** (`EnableDomainLogon`).

| User types | Behavior |
|---|---|
| `DOMAIN\user` or `user@domain`, where the domain is an Active Directory domain this machine can reach | The password is checked against the domain. Success: Windows logs on to the domain account. Failure: the logon is denied. The plugins are not run. |
| `DOMAIN\user` / `user@something` with an unknown domain, for example an e-mail address | Left to the plugins |
| `user` on a domain member | First checked against the machine's domain; if that fails, the plugins run |
| `.\user`, `localhost\user`, `MACHINE\user` | Treated as local, see below |

**... but verify user names without a domain locally first**
(`PreferLocalAuthentication`): a plain `user` is **not** checked against the domain;
it goes to the local account check below and then to the plugins.

> A plain user name that exists both in AD and in your pGina source (for example
> LDAP) is first tried against AD. Repeated failures there count as bad password
> attempts on the AD account. Use `PreferLocalAuthentication` or `DOMAIN\user`
> if that is a concern.

An expired AD password is accepted at this step, so Windows asks the user to
change it.

## Local accounts not created by pGina

Setting: **Verify local accounts not created by pGina against the local SAM**
(`SkipPluginsForLocalAccounts`).

If the user name (without domain, or with `.\`) is a local account whose
description does **not** contain `pGina created`, the password is checked against
the local account database and the plugins are not run. Typical use: local
administrators or service accounts that must always be able to log on, even if
the LDAP server is down.

Accounts created by the [Local Machine](../plugins/local-machine.md) plugin of
pGina Plus are marked `pGina created`. Accounts created by pGina 3.x are **not**
marked; if you enable this option, set their description to `pGina created`
(for example `net user <name> /comment:"pGina created"`), otherwise they are
treated as plain Windows accounts.

To keep the plugins running but stop them from taking over existing local
accounts, use the [account protection](../plugins/local-machine.md#account-protection-new-in-110)
of the Local Machine plugin *(new in 1.1.0)*.

## Last user name

Setting: **Display the last logged on user name** (`LastUsernameEnable`). See
[Credential provider](credential-provider.md#last-user-name-new).
