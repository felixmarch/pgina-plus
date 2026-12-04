using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

using pGina.Shared.Settings;
using log4net;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace pGina.Plugin.HttpAuth
{
    class Settings
    {
        private static dynamic m_settings = new pGinaDynamicSettings(PluginImpl.PluginUuid);
        private static ILog m_logger = LogManager.GetLogger("HttpAuthSettings");
        private static string DEFAULT_URL = "https://pginaloginserver/login";

        static Settings()
        {
            try
            {
                m_settings.SetDefault("Loginserver", @DEFAULT_URL);
            }
            catch (Exception)
            {
                // do nothing
            }    
        }

        public static dynamic Store
        {
            get { return m_settings; }
        }

        /// <summary>
        /// Resolve the login server URL, in this order:
        ///  1. the PGINALOGINSERVER environment variable
        ///  2. the "Loginserver" setting, if the administrator changed it from the default
        ///  3. the DNS TXT record "pginaloginserver"
        ///  4. the default URL
        ///
        /// Unlike the pGina fork, a DNS answer never overrides an URL configured by the
        /// administrator and is never written to the registry, so a spoofed DNS answer
        /// cannot permanently redirect the authentication to another server.
        /// </summary>
        public static string resolveSettings()
        {
            string loginServer = _urlByEnvVar();
            if (!string.IsNullOrEmpty(loginServer))
            {
                m_logger.DebugFormat("Login server from ENVVar: {0}", loginServer);
                return loginServer;
            }

            string configured = null;
            try
            {
                configured = m_settings.Loginserver;
            }
            catch (Exception)
            {
                configured = null;
            }

            if (!string.IsNullOrEmpty(configured) && !configured.Equals(DEFAULT_URL, StringComparison.CurrentCultureIgnoreCase))
            {
                m_logger.DebugFormat("Login server from GinaSettings: {0}", configured);
                return configured;
            }

            // try to get URL from DNS
            try
            {
                List<string> entries = _getTxtRecords("pginaloginserver");
                if (entries.Count > 0)
                {
                    loginServer = entries[0].ToString();    // gets the first item
                    m_logger.DebugFormat("Login server from DNS: {0}", loginServer);
                    return loginServer;
                }
            }
            catch (Exception dnsex)
            {
                m_logger.ErrorFormat("DNS lookup failed: {0}", dnsex.Message);
            }

            m_logger.DebugFormat("default Login server url: {0}", DEFAULT_URL);
            return DEFAULT_URL;
        }

        private static void _persist(string url) {
            try
            {
                m_settings.SetSetting("Loginserver", url);
            }
            catch (Exception e)
            {
                m_logger.ErrorFormat("Cannot save settings: {0}", e.ToString());
            }
        }

        /*
         * returns PGINALOGINSERVER environment variable content if set, otherwise null.
         * Setting by environment variable allows easy override of login endpoint address.
         */
        private static string _urlByEnvVar()
        {
            try
            {
                return Environment.GetEnvironmentVariable("PGINALOGINSERVER");
            }
            catch (Exception)
            {
                return null;
            }
        }

        /*
         * Uses http://www.robertsindall.co.uk/blog/getting-dns-txt-record-using-c-sharp/
         * because c# and whole M$osft is crap and has no tools to resolve TXT recs!!!
         */
        private static List<string> _getTxtRecords(string hostname)
        {
            List<string> txtRecords = new List<string>();
            string output;

            var startInfo = new ProcessStartInfo("nslookup");
            startInfo.Arguments = string.Format("-type=TXT {0}", hostname);
            startInfo.RedirectStandardOutput = true;
            startInfo.UseShellExecute = false;
            startInfo.WindowStyle = ProcessWindowStyle.Hidden;

            using (var cmd = Process.Start(startInfo))
            {
                output = cmd.StandardOutput.ReadToEnd();
            }

            MatchCollection matches = Regex.Matches(output, "\"([^\"]*)\"", RegexOptions.IgnoreCase);
            foreach (Match match in matches)
            {
                if (match.Success)
                    txtRecords.Add(match.Groups[1].Value);
            }

            return txtRecords;
        }
    }
}
