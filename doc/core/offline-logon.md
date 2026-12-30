[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](../plugins/README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# Offline logon *(new in 1.1.0)*

Offline logon lets users who logged on successfully before log on again while
their authentication server can't be reached, for example on a laptop away from
the company network. The cached credentials expire after a configurable number
of days.

## Enable

On the **Security & Maintenance** tab of the [configuration tool](configuration.md):

| Option | Setting | Default |
|---|---|---|
| **Allow offline logon with cached credentials while the authentication server is unreachable** | `OfflineLogon` | off |
| **Cached credentials expire after ... day(s)** | `OfflineLogonDays` | 14 (range 1–3650) |

Save and restart the pGina service. Each user then has to log on once while the
server is reachable. The tab shows how many users are cached.

## How it works

1. **Online logon.** After a logon that passed all stages, pGina Plus stores a
   cache entry for the user name that was typed. Every later online logon
   refreshes it and starts the expiry period again.
2. **Server unreachable.** The plugins still run first and try to reach their
   server. If a [supported plugin](#supported-plugins) reports that its server
   is unreachable, pGina Plus checks the typed password against the cache.
3. **Offline logon.** The plugin that accepted the user before counts as
   successful again. For the authorization and gateway stages of supported
   plugins whose server is unreachable, the cached decision and the cached
   groups and attributes are used.
4. **Other plugins run normally.** Local Machine, Single User, Username
   Modification, scripting, pgSMB2 and third-party plugins without support run
   as usual, also during an offline logon.

Cached credentials are accepted only if **all** of these hold:

* The cache entry exists and has not expired.
* Every supported plugin that accepted the user at the last online logon is
  unreachable now. If one of them answers and rejects the user, or has been
  disabled, there is no offline logon.
* No other supported plugin accepted the user in this attempt.
* The password matches.

Because the plugins try their server first, an offline logon takes as long as
their timeouts. Keep timeouts and retries moderate.

The user must type the same user name as before (upper and lower case don't
matter). Empty passwords are never cached.

### Local Machine authentication

If only a plugin without server support, typically
[Local Machine](../plugins/local-machine.md), accepts the user while the server
is unreachable, valid cached credentials still restore the cached groups and
attributes. Without valid cached credentials the result of Local Machine stays
as it is.

> **The expiry only limits access if Local Machine can't accept the user on its
> own.** By default Local Machine is enabled for authentication and accepts the
> last local password indefinitely. To enforce the expiry, disable Local Machine
> authentication or enable *Scramble password after logout*. The Local Machine
> gateway recreates or updates the account during an offline logon.

### Authorization and gateway

* A supported plugin that was already unreachable during authentication is
  skipped, and its cached result is used.
* Other supported plugins run normally. If one of them then finds its server
  unreachable, its partial changes are undone and its cached result is used.
* If a supported **authorization** plugin was enabled after the last online
  logon and its server is unreachable, the offline logon is denied, because
  there is no cached decision. A newly enabled **gateway** plugin is skipped.

## Supported plugins

| Plugin | Counts as unreachable |
|---|---|
| [LDAP](../plugins/ldap.md) | Server down, timeout or connection error (LDAP codes 81, 85, 91). A rejected certificate doesn't count |
| [MySQL](../plugins/mysql-auth.md) | No connection, lost connection, server shutting down, too many connections. Rejected database logins, TLS errors and SQL errors don't count |
| [RADIUS](../plugins/radius.md) | No server answered after all retries, or the server name can't be resolved. Invalid responses don't count |
| [SSHAuth](../plugins/sshauth.md) | Name resolution failed or no TCP connection. Host key and handshake errors don't count |
| [HttpAuth](../plugins/httpauth.md) | Network errors, timeouts, HTTP 502, 503 and 504. Certificate errors and other HTTP errors don't count |
| [Kerberos](../plugins/kerberos.md) | The Kerberos authority can't be contacted |
| [Email](../plugins/email-auth.md) | Name resolution failed, connection refused or timed out |
| [MultiEmail](../plugins/multi-email.md) | The same, for **every** configured server |

Your own plugins can take part too, see
[Writing a plugin](../development/plugins.md#offline-logon-support).

## What is stored

Entries are kept in `HKLM\SOFTWARE\pGina3\OfflineLogonCache`, which only
administrators and SYSTEM can access, and are encrypted with DPAPI (machine
scope). An entry contains:

* a salted PBKDF2-SHA256 verifier of the password (100,000 iterations). **The
  password itself is not stored**,
* the time of the last online logon and the plugins that accepted the user,
* the changes that supported plugins made in each stage: groups, user name,
  domain, full name, description, e-mail, logon script, profile and home
  directory, and the pgSMB2 and scripting attributes.

Data that a plugin keeps elsewhere is not restored. For example, a Session-Timeout
from RADIUS doesn't apply to an offline logon.

If a supported plugin replaces the user's password during the logon, no entry is
stored. Replacements by other plugins, such as Single User, are fine.

The cache is not part of a [configuration export](config-transfer.md).

## Expiry and removal

* The expiry period starts at the last successful online logon. **Offline logons
  don't extend it.** A changed period also applies to existing entries.
* An entry dated more than 10 minutes in the future, which happens when the
  clock was set back, counts as expired.
* If a server was unreachable during the authorization or gateway stage of an
  otherwise successful logon, the existing entry is kept unchanged.

An entry is deleted when:

| Event | |
|---|---|
| The server rejects the cached password | For example after the password was changed elsewhere or the account was disabled. A mistyped password doesn't delete the entry |
| The server accepts the user, but authorization or gateway denies the logon | |
| The user changes the password through pGina Plus | The next online logon creates a new entry |
| An expired entry is used, or another entry is saved | |
| You click **Delete cached credentials** | All entries |
| You disable offline logon in the configuration tool | All entries |

If you disable the feature directly in the registry, the entries stay unused
until you delete the `OfflineLogonCache` key.

## Security considerations

* An account that is disabled on the server keeps working offline until its
  entry expires. Choose a short period.
* Anyone who can cut the computer off from the server can trigger the offline
  path. That is inherent to offline logon.
* An administrator of the computer can read the cache and try to guess weak
  passwords from the verifier.
* Offline logon also applies to unlock and to UAC prompts. Simulations on the
  *Simulation* tab read and write the cache as well.
* [Windows accounts](windows-accounts.md) handled without plugins don't use it.

## Troubleshooting

Look for `OfflineLogon` in the [service log](tools.md#log-files). With
[audit events](security-maintenance.md#audit-events) enabled, offline logons are
recorded as event 4102.

| Message | Cause |
|---|---|
| "The authentication server can't be reached and the offline logon for this account has expired." | The user has to log on online once |
| "... the password doesn't match the cached credentials." | Wrong password, or a new password that was never used online on this computer |
| "Offline logon isn't possible because the configuration changed. ..." | An authorization plugin was added after the last online logon |
| Log: `no cached credentials for ...` | No online logon since the feature was enabled, or a different spelling of the user name |
| Log: `the plugin that accepted this user before is reachable or disabled` | The plugin reported an ordinary failure. Check the plugin's own log lines |
