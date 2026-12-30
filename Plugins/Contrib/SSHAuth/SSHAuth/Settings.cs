using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

using pGina.Shared.Settings;

namespace pGina.Plugin.SSHAuth
{
    public class Settings
    {
        private static dynamic m_settings = new pGinaDynamicSettings(PluginImpl.PluginUuid);

        static Settings()
        {
            m_settings.SetDefault("Host", "localhost");
            m_settings.SetDefault("Port", "22");
            m_settings.SetDefault("VerifyHostKey", false);
            m_settings.SetDefault("HostKeyFingerprint", "");
            m_settings.SetDefault("KnownHostsFile", "");
            m_settings.SetDefault("KeyboardInteractive", false);
            m_settings.SetDefault("DisablePassword", false);
            m_settings.SetDefault("UseUtf8Credentials", false);
            m_settings.SetDefault("KeyboardInteractiveOnce", false);
        }

        public static dynamic Store
        {
            get { return m_settings; }
        }
    }
}
