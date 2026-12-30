using System;
using System.Net;
using System.Net.Security;
using System.Reflection;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

using Microsoft.Win32;

namespace pGina.Shared.Settings
{
    /// <summary>
    /// Optional modern TLS for the whole process (global setting "UseSystemDefaultTls").
    ///
    /// Programs compiled for .NET Framework 4.0 only offer SSL 3.0 and TLS 1.0 by default.
    /// When the setting is enabled, Windows chooses the TLS version (TLS 1.2 and, where
    /// available, TLS 1.3).  When it is disabled nothing is changed.
    /// </summary>
    public static class TlsPolicy
    {
        public const string SettingName = "UseSystemDefaultTls";

        // values of SecurityProtocolType / SslProtocols that .NET 4.0 doesn't define
        private const int SystemDefault = 0;
        private const int Tls11 = 768;
        private const int Tls12 = 3072;

        private static bool m_enabled = false;

        /// <summary>
        /// true if modern TLS was enabled for this process.
        /// </summary>
        public static bool Enabled
        {
            get { return m_enabled; }
        }

        /// <summary>
        /// Applies the global setting to this process.  Must run before the first TLS
        /// connection.  Never throws; returns a description for the log or null if disabled.
        /// </summary>
        public static string ApplyFromSettings()
        {
            try
            {
                dynamic settings = new pGinaDynamicSettings();
                bool enabled = settings.GetSetting(SettingName, false);
                return enabled ? Apply() : null;
            }
            catch (Exception e)
            {
                return "Unable to enable modern TLS: " + e.Message;
            }
        }

        /// <summary>
        /// Enables modern TLS for this process and returns a description of what was done.
        /// </summary>
        public static string Apply()
        {
            int release = GetFrameworkRelease();
            if (release < 378389)
                return "Modern TLS needs .NET Framework 4.5 or later; the TLS defaults were not changed.";

            SetSwitch("Switch.System.Net.DontEnableSchUseStrongCrypto", false);
            SetSwitch("Switch.System.Net.DontEnableSystemDefaultTlsVersions", false);
            SetSwitch("Switch.System.ServiceModel.DisableUsingServicePointManagerSecurityProtocols", false);

            // The switches only count if .NET hasn't read them yet (e.g. when the option
            // is turned on in the running configuration tool).
            if (release >= 460798 && !LegacyDefaultsInEffect())
            {
                try
                {
                    ServicePointManager.SecurityProtocol = (SecurityProtocolType)SystemDefault;
                    m_enabled = true;
                    return "Modern TLS enabled: Windows chooses the TLS version.";
                }
                catch (NotSupportedException)
                {
                }
            }

            ServicePointManager.SecurityProtocol = (SecurityProtocolType)(Tls12 | Tls11 | (int)SecurityProtocolType.Tls);
            m_enabled = true;
            return "Modern TLS enabled: TLS 1.2, 1.1 and 1.0 are offered.";
        }

        /// <summary>
        /// SslStream.AuthenticateAsClient(host).  Uses the modern TLS versions if enabled,
        /// otherwise exactly the call used before.
        /// </summary>
        public static void AuthenticateAsClient(SslStream stream, string host)
        {
            if (!m_enabled)
            {
                stream.AuthenticateAsClient(host);
                return;
            }

            int protocols = (int)ServicePointManager.SecurityProtocol;
            try
            {
                stream.AuthenticateAsClient(host, new X509CertificateCollection(), (SslProtocols)protocols, false);
            }
            catch (ArgumentException)
            {
                // thrown before the handshake if this process doesn't accept "system default"
                if (protocols != SystemDefault)
                    throw;
                stream.AuthenticateAsClient(host, new X509CertificateCollection(), (SslProtocols)(Tls12 | Tls11 | (int)SslProtocols.Tls), false);
            }
        }

        private static bool LegacyDefaultsInEffect()
        {
            try
            {
                Type switches = typeof(ServicePointManager).Assembly.GetType("System.LocalAppContextSwitches");
                PropertyInfo p = switches == null ? null : switches.GetProperty("DontEnableSystemDefaultTlsVersions", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                return p != null && true.Equals(p.GetValue(null, null));
            }
            catch
            {
                return false;
            }
        }

        private static void SetSwitch(string name, bool value)
        {
            Type appContext = typeof(object).Assembly.GetType("System.AppContext");
            if (appContext == null)
                return;
            MethodInfo setSwitch = appContext.GetMethod("SetSwitch", new Type[] { typeof(string), typeof(bool) });
            if (setSwitch != null)
                setSwitch.Invoke(null, new object[] { name, value });
        }

        /// <summary>
        /// "Release" number of the installed .NET Framework 4.5 or later, 0 if older.
        /// </summary>
        public static int GetFrameworkRelease()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full"))
                {
                    object value = key == null ? null : key.GetValue("Release");
                    return value is int ? (int)value : 0;
                }
            }
            catch
            {
                return 0;
            }
        }
    }
}
