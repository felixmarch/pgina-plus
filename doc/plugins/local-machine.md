[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# Local Machine plugin

GUID `12FA152D-A2E3-4C8D-9535-5DCD49DFCB6D` · Stages: authentication,
authorization, gateway, notification *(new)*, change password · Enabled by default
for authentication and gateway.

Manages the local Windows accounts of pGina plus users and authenticates against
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
  after logout, so the cached local password can't be used without pGina plus.
  * **Only scramble when LocalMachine authentication fails or does not execute**
    (`ScramblePasswordsWhenLMAuthFails`).
  * **Never scramble the passwords for these accounts** (`ScramblePasswordsExceptions`).

Cleanup (scramble/remove) runs in the background every `BackgroundTimerSeconds`
(60) seconds, for users who are no longer logged on.

## Notification *(new, optional)*

Only active if you enable Local Machine for the **Notification** stage. At logon of
an account created by pGina plus (not by pgSMB2), it:

* runs the user's **logon script** (`LoginScript`, for example from the LDAP
  attribute converter) in the user's session,
* sets the **profile quota** policy if `usri4_max_storage` (KB) is set,
* sends an [e-mail notification](../core/service-options.md#e-mail-notification)
  if Windows loaded a **temporary profile**.

## Change password

Changes the password of the local account (if it exists).

## Notes

* Accounts created by pGina 3.x are not marked `pGina created`. See
  [Windows accounts](../core/windows-accounts.md#local-accounts-not-created-by-pgina).
