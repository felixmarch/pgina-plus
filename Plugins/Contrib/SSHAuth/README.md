# SSHAuth plugin

This plugin uses a SSH server for authentication. The plugin connects
to the specified SSH server and attempts to authenticate as the given
user with the "password" authentication method. It is not necessary
for the user to be able to open an actual shell or execute commands on
the SSH server, but note that SSH authentication stage will return
failure if the user shell is set to "/sbin/nologin".

pGina Plus can also verify the server host key, answer a
keyboard-interactive password prompt (optionally sending the password
only once), and send UTF-8 credentials. It also supports the optional
offline logon. Those options are off by default. See
[`doc/plugins/sshauth.md`](../../../doc/plugins/sshauth.md).

## Known issues

* Keyboard-interactive answers a single password prompt only. Extra
  prompts such as one-time codes are not supported. Enable "Send the
  password only once" so that a later prompt doesn't receive the password.

* SSH public-key authentication is not supported.

* No support for changing passwords.

## Libraries

This plugin does most of its work in native code, which is built in a
DLL (SSHAuthNative.dll).

In pGina Plus this DLL (SSHAuthNative.dll, 64 bit: SSHAuthNativex64.dll) is
linked with a static *libssh2* that uses the cryptography of Windows (WinCNG),
so OpenSSL and zlib are not needed. The default build downloads, verifies and
builds libssh2; see SSHAuthNative/README-BUILD.txt.

The host may be a name or an IPv4/IPv6 address; every address returned by
getaddrinfo is tried.

## Author

This SSHAuth plugin for pGina 3.x was developed by David Dumas.

This plugin was inspired by a [pGina 1.x and 2.x plugin also named SSHAuth developed by Ahmed Obied](http://sshauth.sourceforge.net/).  However, due to the significant plugin interface changes for pGina 3.x, this plugin was developed from scratch rather than being derived from that codebase.
