SSHAuthNative build notes (pGina original + fork features merge)
================================================================

The SSHAuth plugin (pGina.Plugin.SSHAuth.dll) does the SSH password
authentication in a native DLL:

    SSHAuthNative.dll       (32 bit)
    SSHAuthNativex64.dll    (64 bit, used by the 64 bit pGina service)

The pGina fork (MutonUfoAI/pgina) shipped prebuilt static libraries of
libssh2 1.8.0, OpenSSL 1.1.0c and zlib 1.2.8 (built with VS 2010) in the
x86\ and x64\ folders.  OpenSSL 1.1.0 is end of life and has known
vulnerabilities, so these binaries are NOT included here.

To build the native DLL:

1. Build current static libraries of zlib, OpenSSL and libssh2 for 32 and
   64 bit (see README.txt and dependency_compile.cmd for the procedure the
   fork used; use current releases of the libraries) and copy them to

       x86\zlibstat.lib x86\libssl.lib x86\libcrypto.lib x86\libssh2.lib x86\libssh2.h
       x64\zlibstat.lib x64\libssl.lib x64\libcrypto.lib x64\libssh2.lib x64\libssh2.h

   (the library names are set in SSHAuthNative.vcxproj).

2. From the repository root run:

       msbuild pGinaBuild.msbuild.xml /t:BuildSSHAuthNative

   This builds both DLLs into Plugins\Contrib\bin, next to the plugin.

The SSHAuthNative project is not part of SSHAuth.sln and not part of the
default build, so the default build works without these libraries.  If the
native DLL is missing, the SSHAuth plugin fails the authentication with a
clear error message instead of crashing.
