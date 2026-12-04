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

Limitations: no *keyboard-interactive* authentication (which many servers offer
instead of *password*), no password change, only the first address of the host
name is used.

## Native library

The SSH work is done by `SSHAuthNative.dll` / `SSHAuthNativex64.dll`, built with
libssh2, OpenSSL and zlib. The fork shipped prebuilt libraries with OpenSSL
1.1.0c, which is end-of-life and vulnerable; they are **not** included in pGina
plus. Build the native library with current libraries as described in
[`README-BUILD.txt`](../../Plugins/Contrib/SSHAuth/SSHAuthNative/README-BUILD.txt):

```
msbuild pGinaBuild.msbuild.xml /t:BuildSSHAuthNative
```

Without the native library the plugin fails the logon with "The SSHAuth native
library ... is not installed".
