using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

using Microsoft.Win32;

using pGina.Shared.Interfaces;
using pGina.Shared.Settings;
using pGina.Shared.Types;

namespace pGina.Core
{
    public enum HealthSeverity
    {
        /// <summary>Logons are likely to fail or to be accepted without a real check.</summary>
        Error = 0,
        /// <summary>A risky setting.</summary>
        Warning = 1,
        /// <summary>A suggestion.</summary>
        Info = 2
    }

    public class HealthFinding
    {
        public HealthSeverity Severity { get; private set; }
        public string Area { get; private set; }
        public string Message { get; private set; }

        public HealthFinding(HealthSeverity severity, string area, string message)
        {
            Severity = severity;
            Area = area;
            Message = message;
        }

        public override string ToString()
        {
            return string.Format("[{0}] {1}: {2}", Severity, Area, Message);
        }
    }

    /// <summary>
    /// Checks the saved configuration for risky or incomplete settings.  Only reads
    /// settings; it changes nothing and doesn't contact any server.
    /// </summary>
    public static class HealthCheck
    {
        internal static readonly Guid LocalMachine = new Guid("12FA152D-A2E3-4C8D-9535-5DCD49DFCB6D");
        internal static readonly Guid Ldap = new Guid("0F52390B-C781-43AE-BD62-553C77FA4CF7");
        internal static readonly Guid Radius = new Guid("350047A0-2D0B-4E24-9F99-16CD18D6B142");
        internal static readonly Guid Ssh = new Guid("CC35057C-ACA8-499C-B127-AE4CF978F238");
        internal static readonly Guid MySql = new Guid("A89DF410-53CA-4FE1-A6CA-4479B841CA19");
        internal static readonly Guid MySqlLogger = new Guid("B68CF064-9299-4765-AC08-ACB49F93F892");
        internal static readonly Guid SessionLimit = new Guid("D73131D7-7AF2-47BB-BBF4-4F8583B44962");
        internal static readonly Guid Http = new Guid("C4FF794F-5843-4BEF-90BA-B5E4E488C662");
        internal static readonly Guid Kerberos = new Guid("16E22B15-4116-4FA4-9BB2-57D54BF61A43");
        internal static readonly Guid Email = new Guid("EC3221A6-621F-44CE-B77B-E074298D6B4E");
        internal static readonly Guid MultiEmail = new Guid("85F2FF31-0B1D-4D01-A462-635059343FE3");
        internal static readonly Guid Sample = new Guid("16FC47C0-F17B-4D99-A820-EDBF0B0C764A");
        internal static readonly Guid SingleUser = new Guid("81F8034E-E278-4754-B10C-7066656DE5B7");
        internal static readonly Guid SingleUserSwitcher = new Guid("7231F5C3-EA88-4790-8733-65A904CBD967");
        internal static readonly Guid Scripting = new Guid("EA94CEBF-6ED1-454A-B333-81C4FAD61FA4");

        internal const int Auth = 2, Authz = 4, Gateway = 8, Notify = 16, ChangePassword = 32;

        /// <summary>
        /// Checks the configuration of this computer.  The plugins must be loaded.
        /// </summary>
        public static List<HealthFinding> Run()
        {
            HealthInput input = new HealthInput();
            input.Read = ReadRegistry;
            input.Secret = delegate(Guid plugin, string name)
            {
                return new pGinaDynamicSettings(plugin).GetEncryptedSetting(name);
            };
            input.FileExists = File.Exists;
            input.FrameworkRelease = TlsPolicy.GetFrameworkRelease();
            input.InstallDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            input.HttpEnvUrl = Environment.GetEnvironmentVariable("PGINALOGINSERVER", EnvironmentVariableTarget.Machine);
            input.ServiceRunning = IsServiceRunning();
            try
            {
                // the largest log in the folder, usually the one of the service
                string log = pGina.Shared.Logging.Logging.GetLogFile();
                string dir = string.IsNullOrEmpty(log) ? Path.Combine(input.InstallDir, "log") : Path.GetDirectoryName(log);
                if (Directory.Exists(dir))
                    input.LogSize = new DirectoryInfo(dir).GetFiles("*.txt").Select(f => f.Length).DefaultIfEmpty(0).Max();
            }
            catch { }

            foreach (IPluginBase p in PluginLoader.AllPlugins)
            {
                int mask = 0;
                if (p is IPluginAuthentication && PluginLoader.IsEnabledFor<IPluginAuthentication>(p)) mask |= Auth;
                if (p is IPluginAuthorization && PluginLoader.IsEnabledFor<IPluginAuthorization>(p)) mask |= Authz;
                if (p is IPluginAuthenticationGateway && PluginLoader.IsEnabledFor<IPluginAuthenticationGateway>(p)) mask |= Gateway;
                if (p is IPluginEventNotifications && PluginLoader.IsEnabledFor<IPluginEventNotifications>(p)) mask |= Notify;
                if (p is IPluginChangePassword && PluginLoader.IsEnabledFor<IPluginChangePassword>(p)) mask |= ChangePassword;
                input.AddPlugin(p.Uuid, p.Name, mask, p is IReportsServerAvailability);
            }
            input.GatewayOrder = PluginLoader.GetOrderedPluginsOfType<IPluginAuthenticationGateway>().Select(p => p.Uuid).ToList();
            return Check(input);
        }

        private static object ReadRegistry(Guid plugin, string name)
        {
            string path = plugin == Guid.Empty ? pGinaDynamicSettings.pGinaRoot : string.Format(@"{0}\Plugins\{1}", pGinaDynamicSettings.pGinaRoot, plugin);
            using (RegistryKey key = Registry.LocalMachine.OpenSubKey(path))
                return key == null ? null : key.GetValue(name);
        }

        private static bool? IsServiceRunning()
        {
            try
            {
                using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                    Path.Combine(Environment.SystemDirectory, "sc.exe"), "query pGina") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }))
                {
                    string output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit();
                    if (p.ExitCode != 0)
                        return false;
                    return Regex.IsMatch(output, @":\s*4\s+RUNNING");
                }
            }
            catch
            {
                return null;
            }
        }

        internal static List<HealthFinding> Check(HealthInput input)
        {
            Checker c = new Checker(input);
            c.RunAll();
            return c.Findings.OrderBy(f => f.Severity).ToList();
        }

        private class Checker
        {
            private readonly HealthInput m_in;
            public readonly List<HealthFinding> Findings = new List<HealthFinding>();
            private Guid m_plugin = Guid.Empty;
            private string m_area = "General";
            private readonly List<string> m_tlsUsers = new List<string>();

            public Checker(HealthInput input) { m_in = input; }

            public void RunAll()
            {
                Section(Guid.Empty, "General", General);
                Section(LocalMachine, "Local Machine", CheckLocalMachine);
                Section(Ldap, "LDAP", CheckLdap);
                Section(Radius, "RADIUS", CheckRadius);
                Section(Ssh, "SSHAuth", CheckSsh);
                Section(MySql, "MySQL", CheckMySql);
                Section(MySqlLogger, "MySQL Logger", CheckMySqlLogger);
                Section(Http, "HttpAuth", CheckHttp);
                Section(Kerberos, "Kerberos", CheckKerberos);
                Section(Email, "Email", CheckEmail);
                Section(MultiEmail, "Multi Email", CheckMultiEmail);
                Section(Sample, "Sample", CheckSample);
                Section(SingleUser, "Single User", CheckSingleUser);
                Section(SingleUserSwitcher, "Single User Switcher", CheckSingleUser);
                Section(Scripting, "Scripting", CheckScripting);
                Section(SessionLimit, "Session Limit", CheckSessionLimit);
                Section(Guid.Empty, "General", OptionalFeatures);
            }

            private void Section(Guid plugin, string area, Action check)
            {
                if (plugin != Guid.Empty && m_in.Mask(plugin) == 0)
                    return;
                m_plugin = plugin;
                m_area = area;
                try { check(); }
                catch (Exception e) { Add(HealthSeverity.Warning, "The settings could not be checked: " + e.Message); }
            }

            private void Add(HealthSeverity s, string message, params object[] args)
            {
                Findings.Add(new HealthFinding(s, m_area, args.Length == 0 ? message : string.Format(message, args)));
            }
            private void Error(string m, params object[] a) { Add(HealthSeverity.Error, m, a); }
            private void Warn(string m, params object[] a) { Add(HealthSeverity.Warning, m, a); }
            private void Note(string m, params object[] a) { Add(HealthSeverity.Info, m, a); }

            private bool On(int stage) { return (m_in.Mask(m_plugin) & stage) != 0; }
            private bool IsOn(Guid plugin, int stage) { return (m_in.Mask(plugin) & stage) != 0; }

            private bool Bool(string name, bool def) { return Bool(m_plugin, name, def); }
            private bool Bool(Guid plugin, string name, bool def)
            {
                object v = m_in.Read(plugin, name);
                if (v == null) return def;
                if (v is bool) return (bool)v;
                if (v is int) return (int)v != 0;
                bool b;
                return bool.TryParse(Convert.ToString(v).Trim(), out b) ? b : def;
            }

            private int Int(string name, int def)
            {
                object v = m_in.Read(m_plugin, name);
                if (v == null) return def;
                if (v is int) return (int)v;
                int i;
                return int.TryParse(Convert.ToString(v).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out i) ? i : def;
            }

            private string Str(string name, string def)
            {
                object v = m_in.Read(m_plugin, name);
                return v == null ? def : Convert.ToString(v).Trim();
            }

            private string[] List(string name)
            {
                object v = m_in.Read(m_plugin, name);
                string[] list = v as string[] ?? (v == null ? new string[0] : new string[] { Convert.ToString(v) });
                return list.Select(s => (s ?? "").Trim()).Where(s => s.Length > 0).ToArray();
            }

            private string Secret(string name)
            {
                try { return m_in.Secret(m_plugin, name) ?? ""; }
                catch (KeyNotFoundException) { return ""; }
                catch
                {
                    Error("The stored secret \"{0}\" can't be decrypted on this computer. Enter it again.", name);
                    return null;
                }
            }

            private static bool IsLocal(string host)
            {
                host = (host ?? "").Trim().ToLowerInvariant();
                return host == "localhost" || host == "127.0.0.1" || host == "::1" || host == "." ||
                    host == Environment.MachineName.ToLowerInvariant();
            }

            private IEnumerable<HealthPlugin> ExternalAuth()
            {
                return m_in.Plugins.Where(p => (p.Mask & Auth) != 0 && p.Id != LocalMachine);
            }

            // ------------------------------------------------------------------ general

            private void General()
            {
                if (m_in.ServiceRunning == false)
                    Error("The pGina service isn't running. Users can't log on through pGina.");

                if (!m_in.Plugins.Any(p => (p.Mask & Auth) != 0))
                    Error("No plugin is enabled for authentication. Every logon through pGina fails.");
                else if (ExternalAuth().Any() && !IsOn(LocalMachine, Gateway) && !IsOn(SingleUser, Gateway) && !IsOn(SingleUserSwitcher, Gateway))
                    Warn("Neither the Local Machine gateway nor a Single User plugin is enabled. Users authenticated by another plugin need an existing Windows account with the same name and password.");

                if (Bool("HidePasswordField", false) && ExternalAuth().Any(p => p.ReportsAvailability))
                    Warn("The password field is hidden, but an authentication plugin needs a password.");

                string mail = Str("notify_email", ""), smtp = Str("notify_smtp", "");
                if ((mail.Length > 0) != (smtp.Length > 0))
                    Warn("Error e-mail notifications need both a recipient and an SMTP server.");
                else if (mail.Length > 0)
                {
                    bool ssl = Bool("notify_ssl", false);
                    if (ssl) m_tlsUsers.Add("error e-mail notifications");
                    else if (Str("notify_user", "").Length > 0 || Bool("notify_cred", false))
                        Warn("Error e-mail notifications send credentials to the SMTP server without SSL.");
                    if (smtp.Split(new char[] { ' ', ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Any(s => !s.Contains(":") || s.EndsWith(":465")))
                        Warn("An SMTP server for error e-mails uses port 465 (the default). The .NET mail client doesn't support implicit TLS on that port; use host:587 with SSL.");
                }

                if (!Bool("LogRotation", false) && m_in.LogSize > 100L * 1024 * 1024)
                    Note("The log file is {0} MB large. Consider enabling log rotation.", m_in.LogSize / (1024 * 1024));
            }

            private void OptionalFeatures()
            {
                m_area = "TLS";
                bool tls = Bool(TlsPolicy.SettingName, false);
                if (tls && m_in.FrameworkRelease < 378389)
                    Error("Modern TLS is enabled but needs .NET Framework 4.5 or later.");
                else if (!tls && m_tlsUsers.Count > 0 && m_in.FrameworkRelease >= 378389)
                    Warn("{0} use(s) TLS, but modern TLS is off, so only SSL 3.0 and TLS 1.0 are offered. Enable \"Let Windows choose the TLS version\" on the Security & Maintenance tab.",
                        string.Join(", ", m_tlsUsers.Distinct().ToArray()));

                m_area = "Offline logon";
                if (Bool("OfflineLogon", false))
                {
                    if (!ExternalAuth().Any(p => p.ReportsAvailability))
                        Error("Offline logon is enabled, but none of the enabled authentication plugins supports it.");
                    if (IsOn(LocalMachine, Auth) && !Bool(LocalMachine, "ScramblePasswords", false) && !Bool(LocalMachine, "RemoveProfiles", false))
                        Warn("Local Machine authentication is enabled too. It accepts the last local password without any expiry, also after the offline logon expired. Disable it or scramble passwords after logoff.");
                    if (Bool("SkipPluginsForLocalAccounts", false))
                        Note("Local accounts that skip the plugins don't use the offline logon.");
                    if (Int("OfflineLogonDays", 14) > 90)
                        Note("Cached credentials stay valid for {0} days. Accounts disabled on the server keep working offline for that long.", Int("OfflineLogonDays", 14));
                }
            }

            // ------------------------------------------------------------------ plugins

            private void CheckLocalMachine()
            {
                if (On(Auth) && ExternalAuth().Any(p => p.ReportsAvailability) && !Bool("ScramblePasswords", false) && !Bool("RemoveProfiles", false) && !Bool(Guid.Empty, "OfflineLogon", false))
                    Note("Local Machine authentication accepts the last local password even if the external server rejects the user. To prevent this, disable it or scramble passwords after logoff.");

                if (!On(Gateway))
                    return;
                if (ExternalAuth().Any() && !Bool("ProtectExistingAccounts", false) && List("ProtectedAccounts").Length == 0 && !IsOn(SingleUser, Gateway))
                    Warn("An external user with the same name as an existing local account (e.g. Administrator) takes over that account. Consider the account protection in the Local Machine settings.");
                if (List("MandatoryGroups").Any(g => g.Equals("Administrators", StringComparison.OrdinalIgnoreCase)))
                    Warn("Every user is added to the local Administrators group.");
                int index = m_in.GatewayOrder.IndexOf(LocalMachine);
                if (index >= 0)
                {
                    string later = string.Join(", ", m_in.GatewayOrder.Skip(index + 1)
                        .Where(g => g == Ldap || g == MySql || g == Http || g == SingleUser || g == SingleUserSwitcher)
                        .Select(g => m_in.Name(g)).ToArray());
                    if (later.Length > 0)
                        Warn("The Local Machine gateway runs before {0}, so changes made there don't reach the local account. Move Local Machine to the end of the gateway order.", later);
                }
            }

            private void CheckLdap()
            {
                string[] hosts = List("LdapHost");
                if (hosts.Length == 0 || hosts.All(h => h.EndsWith("example.com", StringComparison.OrdinalIgnoreCase)))
                    Error("No LDAP server is configured.");

                int enc = Int("EncryptionMethod", 0);
                if (enc == 0)
                {
                    if (hosts.Length == 0 || !hosts.All(IsLocal))
                        Warn("The LDAP connection is unencrypted, so passwords cross the network in plain text. Use SSL/TLS or StartTLS.");
                }
                else if (!Bool("RequireCert", false))
                    Warn("The certificate of the LDAP server isn't verified. Anyone on the network path can impersonate the server.");
                else
                {
                    string cert = Str("ServerCertFile", "");
                    if (cert.Length > 0 && !m_in.FileExists(cert))
                        Error("The LDAP certificate file {0} doesn't exist. The Windows certificate store is used instead.", cert);
                    else if (cert.Length == 0 && !Bool("VerifyCertHostname", true))
                        Warn("The host name in the LDAP certificate isn't verified, so any certificate from a trusted authority is accepted.");
                }
                if (enc == 1 && Int("LdapPort", 389) == 389)
                    Warn("SSL/TLS is selected with port 389. LDAPS usually uses port 636; port 389 needs StartTLS.");

                if (On(Auth) && Bool("AllowEmptyPasswords", false))
                    Error("Empty passwords are allowed. Many LDAP servers accept an empty password as an anonymous bind, which lets anyone log on.");
                if (On(Auth) && Bool("DoSearch", false) && (Str("SearchFilter", "").Length == 0 || List("SearchContexts").Length == 0))
                    Error("Searching for the user DN is enabled, but the search filter or the search context is missing.");
                if (On(Authz))
                {
                    if (Bool("AuthzRequireAuth", false) && !On(Auth))
                        Error("LDAP authorization requires LDAP authentication, but LDAP authentication is disabled.");
                    if (Bool("AuthzAllowOnError", true) && List("GroupAuthzRules").Length > 1)
                        Warn("LDAP authorization lets users in when the LDAP server is unreachable.");
                }
                if (On(ChangePassword) && Bool("UsePasswordModifyOperation", false) && enc == 0)
                    Warn("The Password Modify operation sends the new password in plain text over the unencrypted connection.");
                if (On(Auth) && !Bool("EscapeUsernames", false) && (Bool("DoSearch", false) || On(Authz | Gateway)))
                    Note("Special characters in user names aren't escaped in LDAP searches. Consider the option on the \"Optional features\" tab of the LDAP settings.");
            }

            private void CheckRadius()
            {
                if (Str("Server", "").Length == 0)
                    Error("No RADIUS server is configured.");
                string secret = Secret("SharedSecret");
                if (secret != null && secret.Length == 0)
                    Error("No RADIUS shared secret is configured.");
                else if (secret != null && secret.Length < 16)
                    Warn("The RADIUS shared secret is shorter than 16 characters.");
                if (On(Auth))
                {
                    if (!Bool("EnableAuth", true))
                        Error("The RADIUS authentication stage is enabled, but authentication is switched off in the RADIUS settings.");
                    string mode = Str("MessageAuthenticator", "Off");
                    if (!mode.Equals("Require", StringComparison.OrdinalIgnoreCase))
                        Warn("RADIUS responses without a Message-Authenticator are accepted (BlastRADIUS, CVE-2024-3596). Set Message-Authenticator to Require if your server supports it.");
                    if (Bool("GroupMapping", false) && List("GroupMappingRules").Length == 0)
                        Note("RADIUS group mapping is enabled, but there are no rules.");
                }
            }

            private void CheckSsh()
            {
                if (!On(Auth))
                    return;
                string host = Str("Host", "localhost");
                if (host.Length == 0)
                    Error("No SSH server is configured.");
                if (!Bool("VerifyHostKey", false))
                {
                    if (!IsLocal(host))
                        Warn("The SSH host key isn't verified. Anyone on the network path can impersonate the server and capture passwords.");
                }
                else
                {
                    string fp = Str("HostKeyFingerprint", ""), known = Str("KnownHostsFile", "");
                    if (fp.Length == 0 && known.Length == 0)
                        Error("SSH host key verification is on, but neither a fingerprint nor a known_hosts file is configured.");
                    else if (known.Length > 0 && !m_in.FileExists(known))
                        Error("The known_hosts file {0} doesn't exist.", known);
                }
                bool kbd = Bool("KeyboardInteractive", false);
                if (Bool("DisablePassword", false) && !kbd)
                    Error("Password authentication is disabled and keyboard-interactive is off, so no authentication method is left.");
                if (kbd && !Bool("KeyboardInteractiveOnce", false))
                    Note("Keyboard-interactive answers every prompt with the password, also a later prompt for a one-time code. Consider sending the password only once.");
            }

            private void CheckConnector()
            {
                if (!Bool("UseModernConnector", false))
                {
                    Note("The classic MySQL connector (2011) is used. MySQL 8 and later need the current connector.");
                    return;
                }
                if (m_in.FrameworkRelease < 394802)
                    Error("The current MySQL connector needs .NET Framework 4.6.2 or later.");
                else if (m_in.InstallDir != null && !m_in.FileExists(Path.Combine(m_in.InstallDir, @"lib\mysql\MySqlConnector.dll")))
                    Error(@"The current MySQL connector is enabled, but its files are missing in lib\mysql of the pGina folder.");
                if (Bool("VerifyServerCertificate", false) && Bool("SkipRevocationCheck", false))
                    Note("The revocation check of the MySQL server certificate is skipped, so revoked certificates are accepted.");
            }

            private void CheckMySql()
            {
                CheckConnector();
                string host = Str("Host", "localhost");
                bool modern = Bool("UseModernConnector", false);
                bool verified = modern && Bool("VerifyServerCertificate", false);
                if (!IsLocal(host) && !verified)
                {
                    if (!Bool("UseSsl", false))
                        Warn("The connection to the MySQL server {0} doesn't require encryption.", host);
                    else
                        Note("The certificate of the MySQL server isn't verified. The current connector offers that option.");
                }
                if (Secret("Password") == "secret")
                    Warn("The MySQL password is still the default value.");
                if (On(Authz) && Bool("AuthzRequireMySqlAuth", false) && !On(Auth))
                    Error("MySQL authorization requires MySQL authentication, but MySQL authentication is disabled.");
                if (On(Gateway) && !Bool("PreventLogonOnServerError", false) && List("GroupGatewayRules").Length > 0)
                    Note("If the MySQL server fails during the gateway stage, users log on without their groups.");
            }

            private void CheckMySqlLogger()
            {
                if (!On(Notify))
                    return;
                CheckConnector();
                if (Bool("SessionMode", false))
                {
                    if (Str("SessionTable", "").Length == 0)
                        Error("Session logging is on, but no session table is configured.");
                    if (!Bool("UseNullForOpenSessions", false))
                        Note("Open sessions are stored with a zero date, which MySQL 5.7 and later reject by default.");
                }
                if (Bool("EventMode", true) && Str("EventTable", "pGinaLog").Length == 0)
                    Error("Event logging is on, but no event table is configured.");
            }

            private void CheckHttp()
            {
                if (!On(Auth))
                {
                    if (On(Gateway))
                        Warn("The HttpAuth gateway only works together with HttpAuth authentication.");
                    return;
                }
                string url = string.IsNullOrEmpty(m_in.HttpEnvUrl) ? Str("Loginserver", "") : m_in.HttpEnvUrl;
                if (url.Length == 0 || url.Equals("https://pginaloginserver/login", StringComparison.OrdinalIgnoreCase))
                {
                    Warn("No HttpAuth server is configured. The address is looked up in the DNS TXT record \"pginaloginserver\".");
                    m_tlsUsers.Add("HttpAuth");
                    return;
                }
                Uri uri;
                if (!Uri.TryCreate(url, UriKind.Absolute, out uri))
                    Error("The HttpAuth address {0} isn't a valid URL.", url);
                else if (uri.Scheme == Uri.UriSchemeHttps)
                    m_tlsUsers.Add("HttpAuth");
                else if (!uri.IsLoopback)
                    Warn("HttpAuth sends passwords unencrypted to {0}. Use an https:// address.", url);
            }

            private void CheckKerberos()
            {
                if (On(Auth) && Str("Realm", "").Length == 0)
                    Error("No Kerberos realm is configured.");
            }

            private void CheckEmail()
            {
                if (!On(Auth))
                    return;
                if (Str("Server", "").Length == 0)
                    Error("No mail server is configured.");
                int port;
                if (!int.TryParse(Str("Port", ""), out port) || port < 1 || port > 65535)
                    Error("The port of the mail server is missing or invalid.");
                if (Bool("UseSsl", true))
                    m_tlsUsers.Add("Email");
                else
                    Warn("The connection to the mail server is unencrypted, so passwords may cross the network in plain text.");
            }

            private void CheckMultiEmail()
            {
                if (!On(Auth))
                    return;
                string json = Str("Servers", "");
                MatchCollection servers = Regex.Matches(json, @"\{[^{}]*\}");
                if (servers.Count == 0)
                {
                    Error("No mail server is configured.");
                    return;
                }
                foreach (Match s in servers)
                {
                    string name = Regex.Match(s.Value, "\"Server\"\\s*:\\s*\"([^\"]*)\"").Groups[1].Value;
                    if (Regex.IsMatch(s.Value, "\"UseSsl\"\\s*:\\s*true", RegexOptions.IgnoreCase))
                        m_tlsUsers.Add("Multi Email");
                    else
                        Warn("The connection to the mail server {0} is unencrypted, so passwords may cross the network in plain text.", name);
                }
            }

            private void CheckSample()
            {
                if (On(Auth))
                    Error("The Sample plugin is enabled for authentication. It accepts every user name that starts with \"p\", with any password.");
            }

            private void CheckSingleUser()
            {
                if (!On(Gateway))
                    return;
                string user = Str("Username", "Username");
                if (user.Length == 0 || user == "Username")
                    Error("No shared account is configured.");
                if (Secret("Password") == "")
                    Warn("No password is stored for the shared account.");
                if (Bool("RequirePlugins", false))
                {
                    foreach (string id in List("RequiredPluginList"))
                    {
                        Guid g;
                        if (Guid.TryParse(id, out g) && !IsOn(g, Auth))
                            Warn("The plugin {0} is required, but it isn't enabled for authentication.", m_in.Name(g));
                    }
                }
            }

            private void CheckScripting()
            {
                List<string> scripts = new List<string>();
                if (On(Auth)) scripts.AddRange(List("authe_sys"));
                if (On(Authz)) scripts.AddRange(List("autho_sys"));
                if (On(Gateway)) scripts.AddRange(List("gateway_sys"));
                if (On(Notify)) { scripts.AddRange(List("notification_sys")); scripts.AddRange(List("notification_usr")); }
                if (On(ChangePassword)) { scripts.AddRange(List("changepwd_sys")); scripts.AddRange(List("changepwd_usr")); }

                // the first field says whether the script receives the password
                string[] active = scripts.Where(s => s.StartsWith("True", StringComparison.OrdinalIgnoreCase)).ToArray();
                if (active.Any(s => Regex.IsMatch(s, @"echo %USERNAME% %u %p .*>>%(SystemDrive|PUBLIC)%\\(sys|usr)\.txt")))
                    Error("The example scripts are still configured. They write user names and passwords in plain text to a file.");
                else if (active.Any(s => Regex.IsMatch(s, @"%p(?![A-Za-z%])")))
                    Warn("A script receives the user's password (%p) on its command line, where other programs may see it.");
            }

            private void CheckSessionLimit()
            {
                if (!On(Notify))
                    return;
                int limit = Int("GlobalLimit", 0);
                if (limit <= 0)
                    Note("The Session Limit plugin is enabled, but the limit is 0, so sessions are never logged off.");
                else if (!Bool("WarnBeforeLogoff", false))
                    Note("Users are logged off after {0} minutes without a warning.", limit);
            }
        }
    }

    internal class HealthPlugin
    {
        public Guid Id;
        public string Name;
        public int Mask;
        public bool ReportsAvailability;
    }

    /// <summary>
    /// Input of the health check; Guid.Empty stands for the global settings.
    /// </summary>
    internal class HealthInput
    {
        public Func<Guid, string, object> Read = (p, n) => null;
        public Func<Guid, string, string> Secret = (p, n) => "";
        public Func<string, bool> FileExists = f => true;
        public List<HealthPlugin> Plugins = new List<HealthPlugin>();
        public List<Guid> GatewayOrder = new List<Guid>();
        public int FrameworkRelease = 533320;
        public string InstallDir;
        public string HttpEnvUrl;
        public bool? ServiceRunning;
        public long LogSize;

        // for the regression tests
        public Dictionary<string, object> Values = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        public static HealthInput ForTest()
        {
            HealthInput i = new HealthInput();
            i.Read = (p, n) => { object v; return i.Values.TryGetValue(p + "/" + n, out v) ? v : null; };
            i.Secret = (p, n) => (i.Read(p, n) as string) ?? "";
            return i;
        }

        public void Set(Guid plugin, string name, object value) { Values[plugin + "/" + name] = value; }

        public void AddPlugin(Guid id, string name, int mask, bool reportsAvailability)
        {
            Plugins.Add(new HealthPlugin { Id = id, Name = name, Mask = mask, ReportsAvailability = reportsAvailability });
        }

        public int Mask(Guid id)
        {
            HealthPlugin p = Plugins.FirstOrDefault(x => x.Id == id);
            return p == null ? 0 : p.Mask;
        }

        public string Name(Guid id)
        {
            HealthPlugin p = Plugins.FirstOrDefault(x => x.Id == id);
            return p == null ? id.ToString() : p.Name;
        }
    }
}
