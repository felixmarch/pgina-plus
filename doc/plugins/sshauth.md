[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# SSHAuth plugin *(new)*

GUID `CC35057C-ACA8-499C-B127-AE4CF978F238` · Stage: authentication ·
Author: David Dumas (from the pGina fork)

Authenticates the user by connecting to an SSH server. By default this uses the
*password* authentication method, the Windows ANSI code page, and no host-key
check, the same as pGina Plus 1.0.3. The user does not need a shell on the
server, but a shell like `/sbin/nologin` may make the authentication fail.

| Setting | Default |
|---|---|
| Host | `localhost` |
| Port | `22` |
| Verify SSH host key (`VerifyHostKey`) | off |
| Host key fingerprint (`HostKeyFingerprint`) | empty |
| Known hosts file (`KnownHostsFile`) | empty |
| Keyboard-interactive (`KeyboardInteractive`) | off |
| Send the password only once (`KeyboardInteractiveOnce`) | off |
| Disable password authentication (`DisablePassword`) | off |
| UTF-8 credentials (`UseUtf8Credentials`) | off |

The host may be a name or an IPv4/IPv6 address; all addresses of a name are tried.
Each step waits at most 30 seconds for the server, so an unresponsive server
can't block the logon. A failed key exchange (which happens occasionally, before
the password is sent) is retried up to 3 times.

## Host key verification *(opt-in)*

When **Verify SSH host key** is on, the plugin checks the server key after the
handshake and before the password is sent. Configure a SHA256 fingerprint
(`SHA256:…`, as printed by `ssh-keygen -lf`), an OpenSSH `known_hosts` file, or
both. If both are set, both must match. The configuration dialog doesn't save
verification without either of them. If it is turned on that way in the
registry, the logon fails. **Fetch** in the configuration dialog reads the
current fingerprint from the configured host.

Leave this off to keep the 1.0.3 behaviour.

## Keyboard-interactive and password authentication *(opt-in)*

**Allow keyboard-interactive password prompts** tries *password* first, then
*keyboard-interactive*. Each prompt is answered with the typed Windows password.
By default this includes later prompts that the server sends one after another,
such as one for a one-time code; see
[Send the password only once](#send-the-password-only-once). If the server asks
several questions at the same time, they get empty answers and the logon usually
fails. Windows OpenSSH advertises keyboard-interactive but does not send a
prompt, so this option is for SSH servers that implement keyboard-interactive.

**Disable SSH password authentication** skips the *password* method. Use it
together with keyboard-interactive when the server offers only that method. The
configuration dialog only saves it while keyboard-interactive is on.

SSH public-key authentication is not part of this release.

### Send the password only once

Some servers ask several questions one after another, for example the password
and then a one-time code. By default each of these rounds is answered with the
password.

**Send the password only once (answer later prompts empty)**
(`KeyboardInteractiveOnce`) answers only the first prompt with the password.
Every later prompt gets an empty answer, and informational rounds without a
prompt are skipped. If the server then rejects the logon, the message is "SSH
keyboard-interactive asked for more than the password".

The option only limits keyboard-interactive. Unless *password* authentication is
disabled, the password is still tried with that method first.

## Non-ASCII credentials *(opt-in)*

By default user names and passwords are sent in the Windows ANSI code page.
Turn on **Send user names and passwords as UTF-8** when the SSH server expects
UTF-8. The server and the Windows account must use the same encoding.

## Offline logon

The plugin supports [offline logon](../core/offline-logon.md) when the host name
can't be resolved or no TCP connection can be made.

## Limitations

No password change. Keyboard-interactive supports a password-style prompt only.
SSH key authentication is not included.

**Security:** with host-key verification off, whoever answers at the configured
host and port receives the user's password. Use that default only where the
network path to the SSH server is trusted.

## Native library

The SSH work is done by `SSHAuthNative.dll` (32 bit) and `SSHAuthNativex64.dll`
(64 bit), installed next to the plugin in `Plugins\Contrib`. Since pGina Plus 1.0.3
they are built with **libssh2 1.11.1** and the cryptography of Windows (WinCNG):
no OpenSSL or zlib is included, and the cryptography is updated by Windows Update.
The fork's prebuilt libraries with the end-of-life OpenSSL 1.1.0c are not used.

They are part of the default build, which downloads and verifies the libssh2 source
once, see [`README-BUILD.txt`](../../Plugins/Contrib/SSHAuth/SSHAuthNative/README-BUILD.txt).
The GitHub build tests them against the OpenSSH server of Windows
(see [Tests](../development/README.md#tests)).

Without the native library the plugin fails the logon with "The SSHAuth native
library ... is not installed".
