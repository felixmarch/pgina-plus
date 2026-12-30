[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# Local Machine plugin

GUID `12FA152D-A2E3-4C8D-9535-5DCD49DFCB6D` · Stages: authentication,
authorization, gateway, notification *(new)*, change password · Enabled by default
for authentication and gateway.

Manages the local Windows accounts of pGina Plus users and authenticates against
the local account database (SAM).

## Authentication

Checks the user name and password against the local accounts.

* **Always authenticate local users** (`AlwaysAuthenticate`, default on): check the
  local account even if an earlier plugin already authenticated the user. If off,
  Local Machine only authenticates as a fallback when no earlier plugin succeeded.
  The result is also used for *Only scramble when LocalMachine authentication
  fails* (see below).

## Authorization

* **Authorize all authenticated users**, or only if
* **Require local administrator group membership** (`AuthzLocalAdminsOnly`), or
* **Require membership in one of the following local groups** (`AuthzLocalGroups`).
  Group names or SIDs are allowed.
* **Mirror groups from local user** (`MirrorGroupsForAuthdUsers`): users
  authenticated by Local Machine get the groups of their local account, for later
  plugins.

## Gateway

Makes sure the user has a local account:

1. creates the account if it does not exist *(new: its description is
   `pGina created`)*,
2. sets its password to the password used at logon,
3. sets full name and description if a plugin provided them,
4. *(new)* sets the **home directory**, **home drive** and **roaming profile path**
   if a plugin provided them (`usri4_home_dir`, `usri4_home_dir_drive`,
   `usri4_profile`, for example from the [LDAP attribute converter](ldap.md#attribute-converter);
   `%u` = user name),
5. syncs the local group memberships with the groups collected by the plugins, and
   adds the **mandatory groups** (`MandatoryGroups`).

Options:

* **Failure to create or join local groups should prevent login** (`GroupCreateFailIsFail`).
* **Remove account and profile after logout when account does not exist prior to
  logon** (`RemoveProfiles`). Temporary accounts are deleted, including the profile
  and *(new)* leftover `ProfileList` registry keys.
* **Scramble password after logout** (`ScramblePasswords`): set a random password
  after logout, so the cached local password can't be used without pGina Plus.
  * **Only scramble when LocalMachine authentication fails or does not execute**
    (`ScramblePasswordsWhenLMAuthFails`).
  * **Never scramble the passwords for these accounts** (`ScramblePasswordsExceptions`).

Cleanup (scramble/remove) runs in the background every `BackgroundTimerSeconds`
(60) seconds, for users who are no longer logged on.

## Account protection *(new in 1.1.0)*

By default the gateway takes over any existing local account that has the same
name as the authenticated user: it resets the password and replaces the group
memberships. A user named `Administrator` on an external server would therefore
get the local Administrator account.

The **Account protection...** button at the bottom of the plugin settings opens
these options. All are off or empty by default.

| Option | Setting |
|---|---|
| Don't take over existing local accounts that pGina didn't create | `ProtectExistingAccounts` |
| Existing accounts that pGina may take over anyway | `AllowedExistingAccounts` (list) |
| Protected accounts | `ProtectedAccounts` (list) |
| Don't reset the local password if it is unchanged | `KeepUnchangedPassword` |
| Use a cryptographic random generator for scrambled passwords | `SecureRandomPasswords` |

### Existing accounts

With **Don't take over existing local accounts that pGina didn't create**, the
gateway handles a logon like this:

| Local account | Result |
|---|---|
| Doesn't exist | Created as usual |
| Managed by pGina | Updated as usual |
| Any other account, and the user entered its current local password | Logon succeeds; the account is left unchanged |
| Any other account, with a different or empty password | Logon denied: "This local account is protected and can't be used for this logon." |

An account counts as managed by pGina if

* its description contains `pGina created`, or
* it is listed under **Existing accounts that pGina may take over anyway**, or
* pGina created or updated it earlier while this protection was on. The SIDs of
  these accounts are remembered in `ManagedAccounts`.

While the protection is on, a description supplied by another plugin gets the
suffix `(pGina created)`, so the marker is kept.

> **Upgrades from pGina 3.x:** accounts created by older versions have no marker.
> Add them to the list of allowed accounts (or set their description to
> `pGina created`) before you enable the protection. Otherwise their users can
> only log on as long as their password equals the local one, and their groups
> are no longer updated.

### Protected accounts

**Protected accounts** works independently of the option above and takes
precedence over it. pGina never creates or changes an account on this list, even
if it created the account earlier. Only someone who enters the current local
password can log on with it, and the account stays unchanged. If no such account
exists, the logon is denied.

Both lists take one entry per line:

* an account name, case-insensitive; a `COMPUTER\` prefix is ignored,
* a pattern with `*` and `?`, for example `svc_*`,
* a SID, for example `S-1-5-21-...-1001`.

`Administrator` and `Guest` also match the built-in accounts when they were
renamed or have a localized name.

### Accounts left unchanged

For these accounts the gateway changes nothing: no password, groups, profile
settings or cleanup after logoff. A pending cleanup of an account that was put on
the protected list in the meantime is dropped. The SID and description are still
passed on to later plugins.

Unless Local Machine already authenticated the same user in this logon, the local
password is verified with a network logon. If a policy denies network logons to
that account, the check fails.

The protection applies to the gateway stage. Changing the password of such an
account through pGina Plus remains possible for someone who knows the current
password.

If you combine the protection with [Single User](single-user.md), put the shared
account on the list of allowed accounts when pGina should manage it.

### Keep unchanged passwords

**Don't reset the local password if it is unchanged** skips the password reset
when the local account already has that password. Resetting a password through
the administrative interface can make EFS-encrypted files and stored credentials
inaccessible, and can conflict with password history and minimum age policies.
When the password has changed, or was scrambled, this adds one failed local logon
check before the reset.

### Stronger random passwords

**Use a cryptographic random generator for scrambled passwords** replaces the
generator used by *Scramble password after logout*. The 30-character passwords
contain upper and lower case letters, digits and symbols.

## Notification *(new, optional)*

Only active if you enable Local Machine for the **Notification** stage. At logon of
an account created by pGina Plus (not by pgSMB2), it:

* runs the user's **logon script** (`LoginScript`, for example from the LDAP
  attribute converter) in the user's session,
* sets the **profile quota** policy if `usri4_max_storage` (KB) is set,
* sends an [e-mail notification](../core/service-options.md#e-mail-notification)
  if Windows loaded a **temporary profile**.

## Change password

Changes the password of the local account (if it exists).

## Notes

* Accounts created by pGina 3.x are not marked `pGina created`. See
  [Windows accounts](../core/windows-accounts.md#local-accounts-not-created-by-pgina)
  and [Existing accounts](#existing-accounts).
* Local Machine authentication accepts the last local password without expiry.
  See [Offline logon](../core/offline-logon.md#local-machine-authentication) if
  you use that feature.
