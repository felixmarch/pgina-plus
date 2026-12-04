[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# SSHAuth plugin *(new)*

GUID `CC35057C-ACA8-499C-B127-AE4CF978F238` · Stage: authentication ·
Author: David Dumas (from the pGina fork)

Authenticates the user by connecting to an SSH server with the *password*
authentication method. The user does not need a shell on the server, but a shell
like `/sbin/nologin` may make the authentication fail.

| Setting | Default |
|---|---|
| Host | `localhost` |
| Port | `22` |

The host may be a name or an IPv4/IPv6 address; all addresses of a name are tried.
Each step waits at most 30 seconds for the server, so an unresponsive server
can't block the logon. A failed key exchange (which happens occasionally, before
the password is sent) is retried up to 3 times.

Limitations: no *keyboard-interactive* authentication (which many servers offer
instead of *password*), no password change, user names and passwords are passed
in the Windows ANSI code page (use ASCII passwords).

**Security:** the plugin does **not** verify the SSH server's host key. Whoever
answers at the configured host and port receives the user's password. Use it only
where the network path to the SSH server is trusted.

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
