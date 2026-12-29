SSHAuthNative build notes
=========================

The SSHAuth plugin (pGina.Plugin.SSHAuth.dll) does the SSH authentication
in a native DLL, installed next to the plugin:

    SSHAuthNative.dll       (32 bit)
    SSHAuthNativex64.dll    (64 bit, used by the 64 bit pGina service)

It is linked with a static libssh2 that uses the WinCNG crypto backend, i.e.
the cryptography of Windows (bcrypt.dll, crypt32.dll). No OpenSSL and no zlib
are needed, and the cryptography is updated by Windows Update. The DLLs only
depend on Windows and the Visual C++ runtime that the installer installs.

Both DLLs are part of the default build:

    msbuild pGinaBuild.msbuild.xml

The BuildLibssh2 target runs build-libssh2.ps1 once. It downloads the libssh2
source zip from the libssh2 GitHub releases, checks it against the SHA-256
pinned in the script, and builds the static libraries with the CMake of Visual
Studio into deps\x86 and deps\x64 (not committed). Later builds reuse them.

Options:
    /p:Libssh2Zip=<path\libssh2-1.11.1.zip>   use a local copy (offline build)
    /p:SkipSSHAuthNative=true                 build without the native DLLs

To update libssh2, change $Version and $Sha256 in build-libssh2.ps1. Verify
the new zip first: it is signed by Daniel Stenberg (key 27EDEAF22F3ABCEB50DB
9A125CC908FDB71E12C2), the signature is linked on https://libssh2.org/.

The pGina fork shipped prebuilt static libraries of libssh2 1.8.0, OpenSSL
1.1.0c and zlib 1.2.8 (VS 2010). OpenSSL 1.1.0 is end of life with known
vulnerabilities, so they were never included in pGina Plus.

If the native DLL is missing, the SSHAuth plugin fails the authentication with
a clear error message instead of crashing.

The 1.0.3 export ssh_connect_and_pw_auth is unchanged. New exports:
ssh_connect_and_auth (host-key check, keyboard-interactive, credential lengths)
and ssh_get_hostkey_fingerprint (configuration dialog).
