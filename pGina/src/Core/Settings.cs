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
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.IO;
using System.Reflection;

using pGina.Shared.Settings;

namespace pGina.Core
{
    public static class Settings
    {
        public static dynamic s_settings = new pGinaDynamicSettings();
        public static dynamic Get
        {
            get { return s_settings; }
        }        
        
        public static void Init()
        {
            string curPath = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);            
            s_settings.SetDefault("PluginDirectories", new string[] { 
                string.Format(@"{0}\Plugins\Core", curPath),
                string.Format(@"{0}\Plugins\Contrib", curPath)
            });
            s_settings.SetDefault("ServicePipeName", "pGinaPipe");
            s_settings.SetDefault("MaxClients", 25);
            s_settings.SetDefault("TraceMsgTraffic", false);            
            s_settings.SetDefault("SessionHelperExe", "pGina.Service.SessionHelper.exe");
            s_settings.SetDefault("Motd", "pGina Plus %v");
            s_settings.SetDefault("GinaPassthru", false);
            s_settings.SetDefault("ChainedGinaPath", "MSGINA.DLL");
            s_settings.SetDefault("EnableSpecialActionButton", false);
            s_settings.SetDefault("SpecialAction", "Shutdown");
            s_settings.SetDefault("ShowServiceStatusInLogonUi", true);

            s_settings.SetDefault("CredentialProviderFilters", new string[] { });
            s_settings.SetDefault("CredentialProviderDefaultTile", true);

            // Default setup is local machine plugin as enabled for auth and gateway
            s_settings.SetDefault("IPluginAuthentication_Order", new string[] { "12FA152D-A2E3-4C8D-9535-5DCD49DFCB6D" });
            s_settings.SetDefault("IPluginAuthenticationGateway_Order", new string[] { "12FA152D-A2E3-4C8D-9535-5DCD49DFCB6D" });
            s_settings.SetDefault("12FA152D-A2E3-4C8D-9535-5DCD49DFCB6D", 
                (int) (Core.PluginLoader.State.AuthenticateEnabled | Core.PluginLoader.State.GatewayEnabled));

            s_settings.SetDefault("UseOriginalUsernameInUnlockScenario", false);
            s_settings.SetDefault("LogonProgressMessage", "Logging on %u...");

            s_settings.SetDefault("HideUsernameField", false);
            s_settings.SetDefault("HidePasswordField", false);

            // ---- Settings for features ported from the pGina fork (MutonUfoAI/pgina) ----
            // All defaults keep the behavior of the original pGina.

            // Display the last logged on user name in the logon screen
            s_settings.SetDefault("LastUsernameEnable", false);
            s_settings.SetDefault("LastUsername", "");

            // Verify domain accounts against Active Directory without running the plugins
            s_settings.SetDefault("EnableDomainLogon", false);
            // With EnableDomainLogon: plain user names (without domain) are not verified against the domain
            s_settings.SetDefault("PreferLocalAuthentication", false);
            // Verify local accounts which were not created by pGina against the local SAM without running the plugins
            s_settings.SetDefault("SkipPluginsForLocalAccounts", false);

            // Delay a system shutdown while plugins still have logoff work to do (minutes, 0 = disabled)
            s_settings.SetDefault("PreshutdownTimeoutMinutes", 0);

            // E-mail notification of errors (disabled while notify_email or notify_smtp is empty)
            s_settings.SetDefault("notify_smtp", "");
            s_settings.SetDefault("notify_email", "");
            s_settings.SetDefault("notify_user", "");
            s_settings.SetDefaultEncryptedSetting("notify_pass", "");
            s_settings.SetDefault("notify_cred", false);
            s_settings.SetDefault("notify_ssl", false);

            // NTP servers used by plugins (e.g. pgSMB2) to get the current time
            s_settings.SetDefault("ntpservers", new string[] { "" });

            // ---- Optional features of pGina Plus 1.1.0, all disabled by default ----

            // Let Windows choose the TLS version for all plugins (TlsPolicy)
            s_settings.SetDefault("UseSystemDefaultTls", false);

            // Offline logon with cached credentials while the server is unreachable
            s_settings.SetDefault("OfflineLogon", false);
            s_settings.SetDefault("OfflineLogonDays", 14);

            // Write logon results to the Windows event log
            s_settings.SetDefault("AuditEvents", false);

            // Rotate the log files by size
            s_settings.SetDefault("LogRotation", false);
            s_settings.SetDefault("LogRotationMaxSizeMB", 10);
            s_settings.SetDefault("LogRotationMaxFiles", 5);

            // Restart the service automatically after a crash
            s_settings.SetDefault("ServiceAutoRestart", false);
            s_settings.SetDefault("ServiceAutoRestartDelaySeconds", 10);
        }

        /// <summary>
        /// Reads an optional global setting; returns the default if it is missing or invalid.
        /// </summary>
        internal static bool GetBool(string name, bool def)
        {
            try
            {
                object value = TestOverrides != null ? Override(name, def) : ((pGinaDynamicSettings)s_settings).GetSetting(name, def).RawValue;
                if (value is bool) return (bool)value;
                if (value is int) return (int)value != 0;
                bool parsed;
                return bool.TryParse(Convert.ToString(value), out parsed) ? parsed : def;
            }
            catch
            {
                return def;
            }
        }

        // replaces the registry in the regression tests
        internal static System.Collections.Generic.Dictionary<string, object> TestOverrides = null;

        private static object Override(string name, object def)
        {
            object value;
            return TestOverrides.TryGetValue(name, out value) ? value : def;
        }

        internal static int GetInt(string name, int def)
        {
            try
            {
                object value = TestOverrides != null ? Override(name, def) : ((pGinaDynamicSettings)s_settings).GetSetting(name, def).RawValue;
                if (value is int) return (int)value;
                int parsed;
                return int.TryParse(Convert.ToString(value), out parsed) ? parsed : def;
            }
            catch
            {
                return def;
            }
        }
    }
}
