/*
	Copyright (c) 2011, pGina Team
	All rights reserved.

	Redistribution and use in source and binary forms, with or without
	modification, are permitted provided that the following conditions are met:
		* Redistributions of source code must retain the above copyright
		  notice, this list of conditions and the following disclaimer.
		* Redistributions in binary form must reproduce the above copyright
		  notice, this list of conditions and the following disclaimer in the
		  documentation and/or other materials provided with the distribution.
		* Neither the name of the pGina Team nor the names of its contributors 
		  may be used to endorse or promote products derived from this software without 
		  specific prior written permission.

	THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
	ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
	WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
	DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE FOR ANY
	DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
	(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
	LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND
	ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
	(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
	SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/
using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Abstractions.WindowsApi;

namespace Abstractions.Windows
{
    public class OsInfo
    {
        public static bool IsVistaOrLater()
        {
            OperatingSystem sys = System.Environment.OSVersion;

            if (sys.Platform == PlatformID.Win32NT &&
                sys.Version.Major >= 6)
                return true;

            return false;
        }

        public static bool IsWindows()
        {
            OperatingSystem sys = System.Environment.OSVersion;

            if (sys.Platform == PlatformID.Win32NT ||
                sys.Platform == PlatformID.Win32S ||
                sys.Platform == PlatformID.Win32Windows ||
                sys.Platform == PlatformID.WinCE)
                return true;

            return false;
        }

        public static bool Is64Bit()
        {
            // Is this equivalent?:  return Environment.Is64BitOperatingSystem;
            return IntPtr.Size == 8;
        }

        public static string OsDescription()
        {
            // Environment.OSVersion lies about the version on Windows 8.1 and later for
            // applications without a compatibility manifest, so also report the real
            // version as returned by RtlGetVersion (fix ported from the pGina fork).
            pInvokes.structenums.OSVERSIONINFOW ver = pInvokes.VersionsInfo();
            return string.Format("OS: {0} (real version {1}.{2}.{3}) Runtime: {4} Culture: {5}",
                System.Environment.OSVersion.VersionString,
                ver.dwMajorVersion, ver.dwMinorVersion, ver.dwBuildNumber,
                System.Environment.Version, CultureInfo.InstalledUICulture.EnglishName);
        }

        // ---- Additions ported from the pGina fork (MutonUfoAI/pgina) ----
        // These use the real OS version (RtlGetVersion), not Environment.OSVersion.

        private static bool IsAtLeast(int major, int minor)
        {
            pInvokes.structenums.OSVERSIONINFOW ver = pInvokes.VersionsInfo();
            if (ver.dwMajorVersion == major && ver.dwMinorVersion >= minor)
                return true;
            if (ver.dwMajorVersion > major)
                return true;

            return false;
        }

        public static bool Is7OrLater()
        {
            return IsAtLeast(6, 1);
        }

        public static bool Is8OrLater()
        {
            return IsAtLeast(6, 2);
        }

        public static bool Is8oneOrLater()
        {
            return IsAtLeast(6, 3);
        }

        public static bool Is10OrLater()
        {
            return IsAtLeast(10, 0);
        }
    }
}
