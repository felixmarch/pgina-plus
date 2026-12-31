using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.ServiceProcess;

namespace pGina.IntegrationTests
{
    // Logons through the installed service against real servers in WSL (servers.sh).
    static class ServerTests
    {
        private const string Host = "server.pgina.test", OtherHost = "other.pgina.test", Dc = "dc.ad.pgina.test";
        private const string Wrong = "Wrong-Password-0";
        private const string LdapBase = "dc=pgina,dc=test", AdBase = "dc=ad,dc=pgina,dc=test";
        private static string m_pw, m_files;
        private static SettingsSnapshot m_defaults;

        private static readonly Dictionary<string, Action<TestRunner>> Servers = new Dictionary<string, Action<TestRunner>>
        {
            { "mysql", MySql }, { "ldap", Ldap }, { "radius", Radius }, { "ssh", Ssh }, { "ad", ActiveDirectory }
        };

        public static void Run(TestRunner t)
        {
            string[] names = Program.Only == null ? Servers.Keys.ToArray() : Program.Only.Split(',');
            foreach (string n in names)
                if (!Servers.ContainsKey(n)) throw new ArgumentException("Unknown server " + n + ", use " + string.Join(",", Servers.Keys.ToArray()));
            if (Program.Root == null) throw new Exception("Run the server tests from the repository.");
            if (names.Contains("ad") && names.Contains("ldap"))
            {
                // both use the LDAP ports: OpenLDAP first, then it makes room for Samba
                names = names.Where(n => n != "ad").Concat(new[] { "ad" }).ToArray();
            }

            m_pw = Util.NewPassword();
            m_files = Path.Combine(Program.WorkDir, "servers");
            Directory.CreateDirectory(m_files);
            t.OnHang = SaveLogs;
            try
            {
                if (!t.Run("Start Linux", r =>
                {
                    Linux.Start();
                    Linux.UseScript(Path.Combine(Program.Root, @"Tests\IntegrationTests\servers.sh"));
                    r.Info("address " + Linux.Address);
                    Machine.SetHosts(Linux.Address, Host, OtherHost, Dc);
                })) return;
                if (!t.Run("Install", r => ServiceTests.Install(r, Program.Installer))) return;
                PGina.Of(Plugin.LocalMachine).List("MandatoryGroups", "Users");
                m_defaults = SettingsSnapshot.Take();

                foreach (string name in names)
                {
                    string server = name;
                    bool ready = t.Run("Start " + server, r =>
                    {
                        if (server == "ad" && names.Contains("ldap")) Linux.Script("stop", "ldap");
                        Linux.Script("setup", m_pw, Linux.ToLinux(m_files), server);
                        r.Pass(server + " is running");
                    });
                    t.SectionLimitMinutes = 8;
                    if (ready) Servers[server](t);
                    t.SectionLimitMinutes = 25;
                }
            }
            finally
            {
                t.OnHang = null;
                SaveLogs();
                try { if (File.Exists(Ca)) Machine.TrustRoot(Ca, false); } catch (Exception) { }
                Machine.SetHosts(null);
                Linux.Stop();
            }
        }

        private static void SaveLogs()
        {
            try
            {
                string logs = Path.Combine(Program.OutputDir, "servers");
                Directory.CreateDirectory(logs);
                if (Linux.Address != null) Linux.Script("logs", Linux.ToLinux(logs));
            }
            catch (Exception e) { Console.WriteLine(e.Message); }
        }

        private static string Ca { get { return Path.Combine(m_files, "ca.pem"); } }
        private static string Cert { get { return Path.Combine(m_files, "server.pem"); } }

        private static void Section(TestRunner t, string name, Action<TestRunner> tests)
        {
            m_defaults.Restore();
            t.Run(name, tests);
            Machine.TrustRoot(Ca, false);
        }

        private static void Chain(string plugin, bool groups = false, bool change = false, string notify = null)
        {
            PGina.Chain c = PGina.Use().Auth(plugin);
            if (groups) c.Authz(plugin).Gateway(plugin, Plugin.LocalMachine); else c.Gateway(Plugin.LocalMachine);
            if (change) c.ChangePassword(plugin);
            if (notify != null) c.Notify(notify);
            PGina.Enable(c);
        }

        // The server is stopped for a moment; the cached logon must work meanwhile.
        private static void Offline(TestRunner t, string server, string user, string group)
        {
            PGina.Global.Set("OfflineLogon", true);
            t.Accepted("online logon with offline logon enabled", user, m_pw);
            t.Check("credentials cached", PGina.Cached(user));
            Linux.Script("stop", server);
            try
            {
                if (group != null && Machine.InGroup(user, group)) Machine.RemoveFromGroup(user, group);
                t.Accepted("offline logon while the server is stopped", user, m_pw);
                if (group != null) t.Check("cached group restored", Machine.InGroup(user, group));
                t.Rejected("wrong password offline", user, Wrong, "doesn't match");
            }
            finally { Linux.Script("start", server); }
            PGina.Global.Set("OfflineLogon", false);
        }

        private static void Changed(TestRunner t, string name, string user, string from, string to)
        {
            LogonResult r = PipeClient.ChangePassword(user, from, to);
            t.Check(name, r.Success, r.Message);
            t.Accepted(name + ": new password works", user, to);
            t.Rejected(name + ": old password refused", user, from);
        }

        // ---------------------------------------------------------------- MySQL

        private static Settings MySqlSettings()
        {
            // "groups", the default name, is a reserved word in MySQL 8
            return PGina.Of(Plugin.MySql).Set("Host", Host).Set("Port", 3306).Set("User", "pgina").Secret("Password", m_pw)
                .Set("Database", "account_db").Set("GroupTableName", "account_groups").Set("UseModernConnector", true);
        }

        private static string MySqlCertificateError()
        {
            try
            {
                string lib = Path.Combine(PGina.InstallDir, @"lib\mysql\MySqlConnector.dll");
                Type type = System.Reflection.Assembly.LoadFrom(lib).GetType("MySqlConnector.MySqlConnection", true);
                string cs = "Server=" + Host + ";User ID=pgina;Password=" + m_pw + ";Database=account_db;SslMode=VerifyFull;Pooling=false";
                using (IDisposable c = (IDisposable)Activator.CreateInstance(type, cs))
                    type.GetMethod("Open").Invoke(c, null);
                return "the connector itself accepts the certificate";
            }
            catch (Exception e) { return e.ToString(); }
        }

        private static void MySql(TestRunner t)
        {
            Section(t, "MySQL 8: current connector and hashes", r =>
            {
                r.Info("server version " + Linux.Sql("SELECT VERSION()"));
                Settings s = MySqlSettings();
                Chain(Plugin.MySql);
                r.Accepted("caching_sha2_password login, SHA256 hash", "pgtsha256", m_pw);
                r.Rejected("wrong password", "pgtsha256", Wrong, "Invalid username or password");
                r.Rejected("unknown user", "pgtnobody", m_pw, "Invalid username or password");
                foreach (string u in new[] { "pgtnone", "pgtmd5", "pgtsha1", "pgtssha512" })
                    r.Accepted("hash of " + u, u, m_pw);

                r.Rejected("bcrypt refused by default", "pgtbcrypt", m_pw);
                r.Rejected("PBKDF2 refused by default", "pgtpbkdf2", m_pw);
                s.Set("AcceptModernHashes", true);
                foreach (string u in new[] { "pgtbcrypt", "pgtpbkdf2", "pgtpasslib" })
                {
                    r.Accepted("hash of " + u, u, m_pw);
                    r.Rejected("wrong password for " + u, u, Wrong, "Invalid username or password");
                }
                r.Accepted("older hashes still work", "pgtsha256", m_pw);

                s.Secret("Password", Wrong);
                r.Rejected("wrong database password", "pgtsha256", m_pw);
            });

            Section(t, "MySQL 8: TLS and public key", r =>
            {
                Settings s = MySqlSettings().Set("UseSsl", true);
                Chain(Plugin.MySql);
                r.Accepted("TLS required", "pgtsha256", m_pw);
                s.Set("VerifyServerCertificate", true);
                r.Rejected("untrusted certificate", "pgtsha256", m_pw);
                Machine.TrustRoot(Ca, true);
                // the plugin doesn't log why a certificate was rejected
                if (!r.Accepted("trusted certificate", "pgtsha256", m_pw).Success) r.Info(MySqlCertificateError());
                s.Set("Host", OtherHost);
                r.Rejected("certificate for another host name", "pgtsha256", m_pw);

                s.Set("Host", Host).Set("VerifyServerCertificate", false).Set("UseSsl", false).Set("Port", 3307);
                r.Rejected("no TLS and no public key retrieval", "pgtsha256", m_pw);
                s.Set("AllowPublicKeyRetrieval", true);
                r.Accepted("public key retrieval without TLS", "pgtsha256", m_pw);
            });

            Section(t, "MySQL 8: groups and offline logon", r =>
            {
                MySqlSettings().List("GroupAuthzRules", PGina.AllowMembers("staff"), PGina.DenyAll)
                    .List("GroupGatewayRules", PGina.MapGroup("staff", "pgtstaff"), PGina.MapGroup("other", "pgtother"));
                Chain(Plugin.MySql, true);
                r.Accepted("member allowed", "pgtsha256", m_pw);
                r.Check("group mapped", Machine.InGroup("pgtsha256", "pgtstaff") && !Machine.InGroup("pgtsha256", "pgtother"));
                r.Rejected("non-member denied", "pgtoutsider", m_pw, "Deny via rule");
                Offline(r, "mysql", "pgtsha256", "pgtstaff");
                r.Accepted("logon after the server is back", "pgtsha256", m_pw);
            });

            Section(t, "MySQL 8: logger", r =>
            {
                MySqlSettings();
                PGina.Of(Plugin.MySqlLogger).Set("Host", Host).Set("Port", "3306").Set("User", "pgina").Secret("Password", m_pw)
                    .Set("Database", "account_db").Set("UseModernConnector", true).Set("EventMode", true).Set("EventTable", "pGinaLog")
                    .Set("SessionMode", true).Set("SessionTable", "sessions").Set("UseNullForOpenSessions", true);
                Chain(Plugin.MySql, false, false, Plugin.MySqlLogger);
                using (ServiceHost h = ServiceHost.Start())
                {
                    r.Accepted("logon", "pgtsha256", m_pw);
                    h.Notify(SessionChangeReason.SessionLogon);
                    r.Equal("logon event", "1", Linux.Sql("SELECT COUNT(*) FROM pGinaLog WHERE Message LIKE '%Logon user: pgtsha256'"));
                    r.Equal("open session has NULL", "1", Linux.Sql("SELECT COUNT(*) FROM sessions WHERE username='pgtsha256' AND logoutstamp IS NULL"));
                    h.Notify(SessionChangeReason.SessionLogoff);
                    r.Equal("logoff event", "1", Linux.Sql("SELECT COUNT(*) FROM pGinaLog WHERE Message LIKE '%Logoff user: pgtsha256'"));
                    r.Equal("session closed", "1", Linux.Sql("SELECT COUNT(*) FROM sessions WHERE username='pgtsha256' AND logoutstamp >= loginstamp"));
                    r.Equal("old zero date kept", "1", Linux.Sql("SELECT COUNT(*) FROM sessions WHERE username='pgtlegacy'"));
                }
            });
        }

        // ---------------------------------------------------------------- OpenLDAP

        private static Settings LdapSettings()
        {
            return PGina.Of(Plugin.Ldap).Set("VerifyCertHostname", true).List("LdapHost", Host).Set("LdapPort", 389).Set("LdapTimeout", 10)
                .Set("EncryptionMethod", 0).Set("RequireCert", false).Set("ServerCertFile", "")
                .Set("DoSearch", false).Set("DnPattern", "uid=%u,ou=people," + LdapBase)
                .Set("SearchDN", "uid=pgtreader,ou=people," + LdapBase).Secret("SearchPW", m_pw)
                .Set("SearchFilter", "(uid=%u)").List("SearchContexts", LdapBase)
                .Set("GroupDnPattern", "cn=%g,ou=groups," + LdapBase).Set("GroupMemberAttrib", "member")
                .Set("UseAuthBindForAuthzAndGateway", false).Set("AuthzAllowOnError", false)
                .List("GroupAuthzRules", "\n2\n1").List("GroupGatewayRules").List("AttribConv");
        }

        private static Settings Ldaps(Settings s) { return s.Set("EncryptionMethod", 1).Set("LdapPort", 636); }

        private static void Ldap(TestRunner t)
        {
            Section(t, "OpenLDAP: authentication", r =>
            {
                Settings s = LdapSettings();
                Chain(Plugin.Ldap);
                r.Accepted("bind with DN pattern", "pgtalice", m_pw);
                r.Rejected("wrong password", "pgtalice", Wrong, "Invalid credentials");
                r.Rejected("unknown user", "pgtnobody", m_pw);
                r.Rejected("empty password", "pgtalice", null, "empty password");

                s.Set("DoSearch", true);
                r.Accepted("search for the DN", "pgtalice", m_pw);
                r.Rejected("unknown user in the search", "pgtnobody", m_pw, "Unable to determine");
                // Windows doesn't allow * in account names, so only the authentication counts here
                PGina.Enable(PGina.Use().Auth(Plugin.Ldap));
                r.Check("wildcard in the user name without escaping", PipeClient.Login("pgtalic*", m_pw).Success);
                Chain(Plugin.Ldap);
                s.Set("EscapeUsernames", true);
                r.Rejected("escaped wildcard", "pgtalic*", m_pw, "Unable to determine");
                r.Accepted("ordinary name with escaping", "pgtalice", m_pw);
            });

            Section(t, "OpenLDAP: TLS", r =>
            {
                Settings s = Ldaps(LdapSettings());
                Chain(Plugin.Ldap);
                r.Accepted("LDAPS", "pgtalice", m_pw);
                s.Set("RequireCert", true).Set("ServerCertFile", Cert);
                r.Accepted("pinned certificate", "pgtalice", m_pw);
                s.Set("ServerCertFile", Ca);
                r.Rejected("other pinned certificate", "pgtalice", m_pw);
                s.Set("ServerCertFile", "");
                r.Rejected("untrusted certificate", "pgtalice", m_pw);
                Machine.TrustRoot(Ca, true);
                r.Accepted("trusted certificate", "pgtalice", m_pw);
                s.List("LdapHost", OtherHost);
                r.Rejected("certificate for another host name", "pgtalice", m_pw);
                s.List("LdapHost", Host).Set("EncryptionMethod", 2).Set("LdapPort", 389);
                r.Accepted("StartTLS with a trusted certificate", "pgtalice", m_pw);
            });

            Section(t, "OpenLDAP: groups, attributes and offline logon", r =>
            {
                Settings s = LdapSettings().List("GroupAuthzRules", PGina.AllowMembers("staff"), PGina.DenyAll)
                    .List("GroupGatewayRules", PGina.MapGroup("staff", "pgtstaff")).List("AttribConv", "Fullname\tcn");
                Chain(Plugin.Ldap, true);
                r.Accepted("member allowed", "pgtalice", m_pw);
                r.Check("group mapped", Machine.InGroup("pgtalice", "pgtstaff"));
                r.Equal("full name from LDAP", "Full pgtalice", Machine.User("pgtalice").FullName);
                r.Rejected("non-member denied", "pgtbob", m_pw, "Deny via rule");

                s.Set("GroupMemberAttrib", "memberUid").List("GroupAuthzRules", PGina.AllowMembers("posix"), PGina.DenyAll)
                    .Set("UseAuthBindForAuthzAndGateway", true).List("GroupGatewayRules", PGina.MapGroup("posix", "pgtstaff"));
                r.Accepted("POSIX group, searched as the user", "pgtalice", m_pw);
                r.Rejected("non-member of the POSIX group", "pgtbob", m_pw, "Deny via rule");
                Offline(r, "ldap", "pgtalice", "pgtstaff");
            });

            Section(t, "OpenLDAP: password change", r =>
            {
                Settings s = Ldaps(LdapSettings()).List("ChangePasswordAttributes", "userPassword\n2");
                Chain(Plugin.Ldap, false, true);
                string next = Util.NewPassword();
                Changed(r, "SSHA1 attribute", "pgtcarol", m_pw, next);
                r.Check("SSHA1 hash stored", Linux.Script("show", "ldaphash", "pgtcarol").StartsWith("{SSHA}"));

                s.Set("UsePasswordModifyOperation", true).List("ChangePasswordAttributes", "userPassword\n1");
                LogonResult c = PipeClient.ChangePassword("pgtdave", Wrong, next);
                r.Check("wrong old password refused", !c.Success, c.Message);
                c = PipeClient.ChangePassword("pgtdave", m_pw, "short");
                r.Check("server policy enforced", !c.Success && c.Message.StartsWith("Password change failed"), c.Message);
                r.Info(c.Message);
                Changed(r, "Password Modify operation", "pgtdave", m_pw, next);
                r.Check("server chose the hash", Linux.Script("show", "ldaphash", "pgtdave").StartsWith("{SSHA}"));
            });
        }

        // ---------------------------------------------------------------- FreeRADIUS

        private static Settings RadiusSettings()
        {
            return PGina.Of(Plugin.Radius).Set("EnableAuth", true).Set("EnableAcct", false).Set("Server", Linux.Address)
                .Set("AuthPort", 1812).Set("AcctPort", 1813).Secret("SharedSecret", m_pw).Set("Timeout", 4000).Set("Retry", 1);
        }

        private static void Radius(TestRunner t)
        {
            Section(t, "FreeRADIUS: authentication and Message-Authenticator", r =>
            {
                Settings s = RadiusSettings();
                Chain(Plugin.Radius);
                r.Accepted("accepted", "pgtrad", m_pw);
                r.Rejected("wrong password", "pgtrad", Wrong, "Access Rejected");
                r.Rejected("reply message shown", "pgtblocked", m_pw, "blocked by the test server");

                using (RadiusRelay relay = new RadiusRelay(Linux.Address, 1812, m_pw))
                {
                    s.Set("Server", "127.0.0.1").Set("AuthPort", relay.Port);
                    relay.Strip = false;
                    r.Accepted("through the relay", "pgtrad", m_pw);
                    r.Check("request unsigned by default", !relay.RequestWasSigned);
                    s.Set("MessageAuthenticator", "Require");
                    r.Accepted("signed reply accepted", "pgtrad", m_pw);
                    r.Check("request signed", relay.RequestWasSigned);
                    r.Rejected("signed rejection", "pgtrad", Wrong, "Access Rejected");

                    relay.Strip = true;
                    long mark = PGina.LogMark();
                    r.Rejected("Require: unsigned reply refused", "pgtrad", m_pw, "Unexpected error");
                    r.Check("reason logged", PGina.Logged(mark, "has no Message-Authenticator, which is required"));
                    s.Set("MessageAuthenticator", "Send");
                    mark = PGina.LogMark();
                    r.Accepted("Send: unsigned reply accepted", "pgtrad", m_pw);
                    r.Check("warning logged", PGina.Logged(mark, "has no Message-Authenticator."));
                }
                s.Set("Server", Linux.Address).Set("AuthPort", 1812).Set("Retry", 0).Set("Timeout", 1500).Secret("SharedSecret", "another secret");
                r.Rejected("wrong shared secret", "pgtrad", m_pw);
            });

            Section(t, "FreeRADIUS: groups, offline logon and accounting", r =>
            {
                Settings s = RadiusSettings().Set("GroupMapping", true).List("GroupMappingRules",
                    "Filter-Id=staff -> pgtstaff", "Class=team-* -> pgtteam", "Service-Type=6 -> pgtadmin",
                    "vendor:9:1=shell:priv-lvl=15 -> pgtcisco", "Filter-Id=guests -> pgtguests");
                Chain(Plugin.Radius);
                r.Accepted("logon with group mapping", "pgtrad", m_pw);
                foreach (string g in new[] { "pgtstaff", "pgtteam", "pgtadmin", "pgtcisco" })
                    r.Check("mapped " + g, Machine.InGroup("pgtrad", g), string.Join(", ", Machine.GroupsOf("pgtrad").ToArray()));
                r.Check("other rule ignored", !Machine.InGroup("pgtrad", "pgtguests"));
                s.Set("Timeout", 1500).Set("Retry", 0);
                Offline(r, "radius", "pgtrad", "pgtstaff");

                s.Set("Timeout", 4000).Set("Retry", 1).Set("EnableAcct", true);
                Chain(Plugin.Radius, false, false, Plugin.Radius);
                using (ServiceHost h = ServiceHost.Start())
                {
                    r.Accepted("logon", "pgtrad", m_pw);
                    h.Notify(SessionChangeReason.SessionLogon);
                    string a = Linux.Script("show", "accounting");
                    r.Contains("accounting started", "Acct-Status-Type = Start", a);
                    r.Contains("accounting user", "User-Name = \"pgtrad\"", a);
                    h.Notify(SessionChangeReason.SessionLogoff);
                    r.Contains("accounting stopped", "Acct-Status-Type = Stop", Linux.Script("show", "accounting"));
                }
            });
        }

        // ---------------------------------------------------------------- OpenSSH

        private static Settings SshSettings(int port)
        {
            return PGina.Of(Plugin.Ssh).Set("Host", Linux.Address).Set("Port", port.ToString()).Set("VerifyHostKey", false)
                .Set("HostKeyFingerprint", "").Set("KnownHostsFile", "").Set("KeyboardInteractive", false)
                .Set("DisablePassword", false).Set("UseUtf8Credentials", false).Set("KeyboardInteractiveOnce", false);
        }

        private static string KnownHosts(string name, string key)
        {
            string[] k = File.ReadAllText(Path.Combine(m_files, key)).Trim().Split(' ');
            return Program.WorkFile(name, "[" + Linux.Address + "]:2201 " + k[0] + " " + k[1] + "\n");
        }

        private static void Ssh(TestRunner t)
        {
            Section(t, "OpenSSH: password and host key", r =>
            {
                Settings s = SshSettings(2201);
                Chain(Plugin.Ssh);
                r.Accepted("password", "pgtssh", m_pw);
                r.Rejected("wrong password", "pgtssh", Wrong, "SSH authentication failed");
                r.Rejected("unknown user", "pgtnobody", m_pw);

                string utf8 = m_pw + "\u00e9\u20ac";
                s.Set("UseUtf8Credentials", true);
                r.Accepted("UTF-8 password", "pgtutf8", utf8);
                s.Set("UseUtf8Credentials", false);

                s.Set("VerifyHostKey", true).Set("HostKeyFingerprint", File.ReadAllText(Path.Combine(m_files, "ssh_fingerprint")).Trim());
                r.Accepted("correct fingerprint", "pgtssh", m_pw);
                s.Set("HostKeyFingerprint", "SHA256:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA");
                r.Rejected("wrong fingerprint", "pgtssh", m_pw, "fingerprint mismatch");
                s.Set("HostKeyFingerprint", "").Set("KnownHostsFile", KnownHosts("known_hosts", "ssh_host.pub"));
                r.Accepted("known_hosts entry", "pgtssh", m_pw);
                s.Set("KnownHostsFile", KnownHosts("known_hosts_other", "ssh_other.pub"));
                r.Rejected("other key in known_hosts", "pgtssh", m_pw, "does not match");

                SshSettings(2201);
                PGina.Global.Set("OfflineLogon", true);
                r.Accepted("online logon", "pgtssh", m_pw);
                s.Set("Port", "2299");
                r.Accepted("offline logon", "pgtssh", m_pw);
            });

            Section(t, "OpenSSH: keyboard-interactive", r =>
            {
                Settings s = SshSettings(2202);
                Chain(Plugin.Ssh);
                r.Rejected("refused by default", "pgtssh", m_pw);
                s.Set("KeyboardInteractive", true);
                r.Accepted("fallback to keyboard-interactive", "pgtssh", m_pw);
                r.Contains("server used keyboard-interactive", "Accepted keyboard-interactive/pam for pgtssh", Linux.Script("show", "sshlog", "kbd"));
                s.Set("DisablePassword", true).Set("KeyboardInteractiveOnce", true);
                r.Accepted("keyboard-interactive only, password sent once", "pgtssh", m_pw);
                r.Rejected("wrong password", "pgtssh", Wrong);

                s.Set("KeyboardInteractiveOnce", false);
                r.Accepted("second prompt gets the password by default", "pgttwice", m_pw);
                s.Set("KeyboardInteractiveOnce", true);
                r.Rejected("second prompt refused with KeyboardInteractiveOnce", "pgttwice", m_pw, "asked for more than the password");
            });
        }

        // ---------------------------------------------------------------- Samba AD

        private static Settings AdSettings()
        {
            return Ldaps(LdapSettings()).List("LdapHost", Dc).Set("DnPattern", "cn=%u,cn=Users," + AdBase)
                .Set("SearchDN", "cn=pgtadout,cn=Users," + AdBase).Set("SearchFilter", "(sAMAccountName=%u)")
                .List("SearchContexts", "cn=Users," + AdBase).Set("GroupDnPattern", "cn=%g,cn=Users," + AdBase);
        }

        private static void ActiveDirectory(TestRunner t)
        {
            Section(t, "Samba AD: authentication and messages", r =>
            {
                Settings s = AdSettings().Set("RequireCert", true);
                Machine.TrustRoot(Ca, true);
                Chain(Plugin.Ldap);
                r.Accepted("bind with DN", "pgtad", m_pw);
                r.Rejected("wrong password", "pgtad", Wrong, "Invalid credentials");
                r.Rejected("generic message by default", "pgtaddisabled", m_pw, "Invalid credentials");
                s.Set("DnPattern", "%u@ad.pgina.test");
                r.Accepted("bind with user principal name", "pgtad", m_pw);
                s.Set("DoSearch", true);
                r.Accepted("search by sAMAccountName", "pgtad", m_pw);

                s.Set("DetailedAdErrors", true);
                r.Rejected("disabled account", "pgtaddisabled", m_pw, "has been disabled");
                r.Rejected("must change password", "pgtadmust", m_pw, "must change your password");
                r.Rejected("expired account", "pgtadexpired", m_pw, "account has expired");
                r.Rejected("locked account", "pgtadlocked", m_pw, "account is locked");
                r.Rejected("wrong password keeps the generic message", "pgtad", Wrong, "Invalid credentials");
            });

            Section(t, "Samba AD: nested groups", r =>
            {
                Settings s = AdSettings().Set("DoSearch", true).List("GroupAuthzRules", PGina.AllowMembers("company"), PGina.DenyAll)
                    .List("GroupGatewayRules", PGina.MapGroup("company", "pgtcompany"));
                Chain(Plugin.Ldap, true);
                r.Rejected("nested member denied by default", "pgtad", m_pw, "Deny via rule");
                s.Set("NestedAdGroups", true);
                r.Accepted("nested member allowed", "pgtad", m_pw);
                r.Check("group mapped", Machine.InGroup("pgtad", "pgtcompany"));
                r.Rejected("non-member denied", "pgtadout", m_pw, "Deny via rule");
                s.Set("DoSearch", false).Set("DnPattern", "%u@ad.pgina.test").Set("UseAuthBindForAuthzAndGateway", true);
                r.Accepted("nested member with user principal name", "pgtad", m_pw);
                r.Check("group mapped again", Machine.InGroup("pgtad", "pgtcompany"));
                Offline(r, "ad", "pgtad", "pgtcompany");
            });

            Section(t, "Samba AD: password change", r =>
            {
                AdSettings().List("ChangePasswordAttributes", "unicodePwd\n16");
                Chain(Plugin.Ldap, false, true);
                Changed(r, "Active Directory password", "pgtadchange", m_pw, Util.NewPassword());
            });
        }
    }
}
