using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Runtime.InteropServices;

using log4net;
using pGina.Shared.Interfaces;
using pGina.Shared.Types;

namespace pGina.Plugin.SSHAuth
{
    public class PluginImpl : IPluginAuthentication, IPluginConfiguration, IReportsServerAvailability
    {
        public const int FlagVerifyHostKey = 1;
        public const int FlagKeyboardInteractive = 2;
        public const int FlagDisablePassword = 4;
        public const int FlagKeyboardInteractiveOnce = 8;

        private ILog m_logger = LogManager.GetLogger("SSHAuth");

        #region Init-plugin
        public static Guid PluginUuid
        {
            get { return new Guid("{CC35057C-ACA8-499C-B127-AE4CF978F238}"); }
        }

        public PluginImpl()
        {
            using (Process me = Process.GetCurrentProcess())
            {
                m_logger.DebugFormat("Plugin initialized on {0} in PID: {1} Session: {2}", Environment.MachineName, me.Id, me.SessionId);
            }
        }

        public string Name
        {
            get { return "SSHAuth"; }
        }

        public string Description
        {
            get { return "SSHAuth plugin"; }
        }

        public Guid Uuid
        {
            get { return PluginUuid; }
        }

        public string Version
        {
            get
            {
                return System.Reflection.Assembly.GetExecutingAssembly().GetName().Version.ToString();
            }
        }
        #endregion

        public void Starting() { }
        public void Stopping() { }

        public void Configure()
        {
            pGina.Plugin.SSHAuth.Configuration myDialog = new pGina.Plugin.SSHAuth.Configuration();
            myDialog.ShowDialog();
        }

        [DllImport("SSHAuthNative.dll", EntryPoint = "ssh_connect_and_pw_auth", CallingConvention = CallingConvention.Cdecl, SetLastError = true)]
        public static extern int ssh_connect_and_pw_authx86(string host, string port, string user, string password, StringBuilder errmsg, int errlen);

        [DllImport("SSHAuthNativex64.dll", EntryPoint = "ssh_connect_and_pw_auth", CallingConvention = CallingConvention.Cdecl, SetLastError = true)]
        public static extern int ssh_connect_and_pw_authx64(string host, string port, string user, string password, StringBuilder errmsg, int errlen);

        public static int ssh_connect_and_pw_auth(string host, string port, string user, string password, StringBuilder errmsg, int errlen)
        {
            return IntPtr.Size == 8 /* 64bit */ ? ssh_connect_and_pw_authx64(host, port, user, password, errmsg, errlen) : ssh_connect_and_pw_authx86(host, port, user, password, errmsg, errlen);
        }

        [DllImport("SSHAuthNative.dll", EntryPoint = "ssh_connect_and_auth", CallingConvention = CallingConvention.Cdecl, SetLastError = true)]
        private static extern int ssh_connect_and_authx86(string host, string port, byte[] user, int userLen, byte[] password, int passwordLen, int flags, string fingerprint, string knownHosts, StringBuilder errmsg, int errlen);

        [DllImport("SSHAuthNativex64.dll", EntryPoint = "ssh_connect_and_auth", CallingConvention = CallingConvention.Cdecl, SetLastError = true)]
        private static extern int ssh_connect_and_authx64(string host, string port, byte[] user, int userLen, byte[] password, int passwordLen, int flags, string fingerprint, string knownHosts, StringBuilder errmsg, int errlen);

        [DllImport("SSHAuthNative.dll", EntryPoint = "ssh_get_hostkey_fingerprint", CallingConvention = CallingConvention.Cdecl, SetLastError = true)]
        private static extern int ssh_get_hostkey_fingerprintx86(string host, string port, StringBuilder fingerprint, int fplen, StringBuilder errmsg, int errlen);

        [DllImport("SSHAuthNativex64.dll", EntryPoint = "ssh_get_hostkey_fingerprint", CallingConvention = CallingConvention.Cdecl, SetLastError = true)]
        private static extern int ssh_get_hostkey_fingerprintx64(string host, string port, StringBuilder fingerprint, int fplen, StringBuilder errmsg, int errlen);

        public static int ssh_connect_and_auth(string host, string port, string user, string password, bool utf8, int flags, string fingerprint, string knownHosts, StringBuilder errmsg, int errlen)
        {
            Encoding encoding = utf8 ? Encoding.UTF8 : Encoding.Default;
            byte[] userBytes = encoding.GetBytes(user ?? "");
            byte[] passwordBytes = encoding.GetBytes(password ?? "");
            string fp = fingerprint ?? "";
            string known = knownHosts ?? "";
            if (IntPtr.Size == 8)
                return ssh_connect_and_authx64(host, port, userBytes, userBytes.Length, passwordBytes, passwordBytes.Length, flags, fp, known, errmsg, errlen);
            return ssh_connect_and_authx86(host, port, userBytes, userBytes.Length, passwordBytes, passwordBytes.Length, flags, fp, known, errmsg, errlen);
        }

        public static int ssh_get_hostkey_fingerprint(string host, string port, StringBuilder fingerprint, int fplen, StringBuilder errmsg, int errlen)
        {
            return IntPtr.Size == 8
                ? ssh_get_hostkey_fingerprintx64(host, port, fingerprint, fplen, errmsg, errlen)
                : ssh_get_hostkey_fingerprintx86(host, port, fingerprint, fplen, errmsg, errlen);
        }

        private static bool ConvertSetting(string name)
        {
            object value = null;
            switch (name)
            {
                case "VerifyHostKey": value = Settings.Store.VerifyHostKey; break;
                case "KeyboardInteractive": value = Settings.Store.KeyboardInteractive; break;
                case "DisablePassword": value = Settings.Store.DisablePassword; break;
                case "UseUtf8Credentials": value = Settings.Store.UseUtf8Credentials; break;
                case "KeyboardInteractiveOnce": value = Settings.Store.KeyboardInteractiveOnce; break;
            }
            if (value is bool)
                return (bool)value;
            if (value == null)
                return false;
            bool parsed;
            return bool.TryParse(value.ToString(), out parsed) && parsed;
        }

        public BooleanResult AuthenticateUser(SessionProperties properties)
        {
            UserInformation userInfo = properties.GetTrackedSingle<UserInformation>();
            string sshHost = Settings.Store.Host;
            string sshPort = Settings.Store.Port;
            StringBuilder errsb = new StringBuilder(1024);
            int rc;

            if (string.IsNullOrEmpty(sshHost))
                return new BooleanResult() { Success = false, Message = "No SSH host configured." };

            bool verifyHostKey = ConvertSetting("VerifyHostKey");
            bool keyboardInteractive = ConvertSetting("KeyboardInteractive");
            bool disablePassword = ConvertSetting("DisablePassword");
            bool useUtf8 = ConvertSetting("UseUtf8Credentials");
            bool useNewPath = verifyHostKey || keyboardInteractive || disablePassword || useUtf8;

            try
            {
                if (!useNewPath)
                {
                    rc = ssh_connect_and_pw_auth(sshHost, sshPort ?? "22", userInfo.Username ?? "", userInfo.Password ?? "", errsb, errsb.Capacity);
                }
                else
                {
                    int flags = 0;
                    if (verifyHostKey) flags |= FlagVerifyHostKey;
                    if (keyboardInteractive) flags |= FlagKeyboardInteractive;
                    if (disablePassword) flags |= FlagDisablePassword;
                    if (keyboardInteractive && ConvertSetting("KeyboardInteractiveOnce")) flags |= FlagKeyboardInteractiveOnce;
                    string fingerprint = Settings.Store.HostKeyFingerprint;
                    string knownHosts = Settings.Store.KnownHostsFile;
                    rc = ssh_connect_and_auth(sshHost, sshPort ?? "22", userInfo.Username ?? "", userInfo.Password ?? "", useUtf8, flags, fingerprint, knownHosts, errsb, errsb.Capacity);
                }
            }
            catch (DllNotFoundException e)
            {
                m_logger.ErrorFormat("SSHAuthNative library not found: {0}", e.Message);
                return new BooleanResult() { Success = false, Message = "The SSHAuth native library (SSHAuthNative.dll / SSHAuthNativex64.dll) is not installed." };
            }
            catch (EntryPointNotFoundException e)
            {
                m_logger.ErrorFormat("SSHAuthNative library is too old: {0}", e.Message);
                return new BooleanResult() { Success = false, Message = "The SSHAuth native library is too old for the configured options." };
            }
            if (rc == 0)
            {
                return new BooleanResult() { Success = true };
            }
            // 2 = name resolution failed, 3/4 = no TCP connection
            if (rc >= 2 && rc <= 4)
                ServerAvailability.ReportUnavailable(properties, PluginUuid);
            return new BooleanResult() { Success = false, Message = errsb.ToString() };
        }
    }
}
