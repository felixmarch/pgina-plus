using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Xml.Linq;

namespace pGina.IntegrationTests
{
    // Logons through the installed service, with a local HttpAuth server.
    static class ServiceTests
    {
        private static HttpAuthServer m_http;
        private const string Protected = "This local account is protected";

        public static void Run(TestRunner t)
        {
            using (m_http = new HttpAuthServer())
            {
                if (Program.PreviousInstaller != null &&
                    !t.Run("Upgrade from " + FileVersionInfo.GetVersionInfo(Program.PreviousInstaller).ProductVersion, Upgrade))
                {
                    PGina.Uninstall();
                    Machine.RemoveTestAccounts();
                }
                if (!PGina.ServiceExists() || !PGina.ServiceReady(5))
                {
                    PGina.Uninstall();
                    if (!t.Run("Install", r => Install(r, Program.Installer))) return;
                }
                t.Run("Prepare", Prepare);
                SettingsSnapshot defaults = SettingsSnapshot.Take();
                t.BeforeSection = delegate
                {
                    defaults.Restore();
                    m_http.Configure();
                };
                t.Run("Logon with a local account", LocalLogon);
                t.Run("Logon with an external account", ExternalLogon);
                t.Run("Audit events", Audit);
                t.Run("Offline logon", Offline);
                t.Run("Offline logon: expiry and removal", OfflineRemoval);
                t.Run("Account protection", Protection);
                t.Run("Unchanged and scrambled passwords", Passwords);
                t.Run("Password change", ChangePassword);
                t.BeforeSection = null;
                defaults.Restore();
                t.Run("Install with a protected configuration", ConfigInstall);
            }
        }

        public static void Install(TestRunner t, string installer, string options = "")
        {
            int rc = PGina.Install(installer, options);
            t.Require("installer exit code 0", rc == 0, "got " + rc);
            t.Require("service answers", PGina.ServiceReady());
        }

        private static void External(bool changePassword = false)
        {
            PGina.Chain c = PGina.Use().Auth(Plugin.HttpAuth).Gateway(Plugin.HttpAuth, Plugin.LocalMachine);
            if (changePassword) c.ChangePassword(Plugin.HttpAuth, Plugin.LocalMachine);
            PGina.Enable(c);
        }

        private static void Prepare(TestRunner t)
        {
            // let the plugins write their default settings before the snapshot
            m_http.Configure();
            External();
            t.Accepted("first logon", "pgtfirst", m_http.Add("pgtfirst", "Users"));
            PGina.Enable(PGina.Use().Auth(Plugin.LocalMachine).Gateway(Plugin.LocalMachine));
        }

        // ---- upgrade ----

        private static Dictionary<string, string> Hashes()
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            using (SHA256 sha = SHA256.Create())
                foreach (string f in Directory.GetFiles(PGina.InstallDir, "*.*", SearchOption.AllDirectories))
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if ((ext == ".dll" || ext == ".exe") && !f.EndsWith("pGina-Uninstall.exe", StringComparison.OrdinalIgnoreCase))
                        d[f.Substring(PGina.InstallDir.Length + 1)] = Convert.ToBase64String(sha.ComputeHash(File.ReadAllBytes(f)));
                }
            return d;
        }

        private static void Upgrade(TestRunner t)
        {
            Install(t, Program.PreviousInstaller);
            m_http.Configure();
            string shared = Util.NewPassword();
            Machine.CreateUser("pgtshared", shared);
            PGina.Of(Plugin.SingleUser).Set("Username", "pgtshared").Secret("Password", shared);
            PGina.Of(Plugin.LocalMachine).List("MandatoryGroups", "Users");
            PGina.Global.Set("Motd", "before the upgrade").Set("LastUsernameEnable", true);
            PGina.Chain redirect = PGina.Use().Auth(Plugin.HttpAuth).Gateway(Plugin.SingleUser);

            string pw = m_http.Add("pgtold", "pgtgroup");
            PGina.Enable(redirect);
            t.Equal("Single User before the upgrade", "pgtshared", t.Accepted("redirected logon before the upgrade", "pgtold", pw).Username);
            External();
            t.Accepted("logon before the upgrade", "pgtold", pw);
            string sid = Machine.Sid("pgtold");
            Dictionary<string, string> before = SettingsSnapshot.Take().AsText();
            Dictionary<string, string> files = Hashes();

            // as documented: run the new installer over the existing installation
            string invalid = Program.WorkFile("invalid.xml", "this is no configuration");
            t.Equal("upgrade with an invalid configuration fails", 3, PGina.Install(Program.Installer, "/CONFIG=\"" + invalid + "\""));
            t.Check("service runs again after the failed upgrade", PGina.ServiceReady(60));

            int rc = PGina.Install(Program.Installer);
            t.Check("upgrade installer exit code 0", rc == 0, "got " + rc);
            t.Require("service answers after the upgrade", PGina.ServiceReady());

            Dictionary<string, string> now = Hashes();
            List<string> kept = new[] { "pGina.Core.dll", "pGina.Service.Impl.dll", @"Plugins\Core\pGina.Plugin.LocalMachine.dll" }
                .Where(f => !now.ContainsKey(f) || (files.ContainsKey(f) && files[f] == now[f])).ToList();
            t.Require("program files replaced", kept.Count == 0, "still the old files: " + string.Join(", ", kept.ToArray()));

            Dictionary<string, string> after = SettingsSnapshot.Take().AsText();
            List<string> changed = before.Where(kv => !after.ContainsKey(kv.Key) || after[kv.Key] != kv.Value).Select(kv => kv.Key).ToList();
            t.Check("all " + before.Count + " settings kept", changed.Count == 0, string.Join(", ", changed.ToArray()));
            foreach (string name in new[] { "UseSystemDefaultTls", "OfflineLogon", "AuditEvents", "LogRotation", "ServiceAutoRestart" })
                t.Equal(name + " is off", "False", PGina.Global.Text(name));
            t.Equal("message of the day kept", "before the upgrade", PipeClient.Motd());

            t.Accepted("logon after the upgrade", "pgtold", pw);
            t.Equal("same local account", sid, Machine.Sid("pgtold"));
            t.Check("groups kept", Machine.InGroup("pgtold", "pgtgroup"));
            PGina.Enable(redirect);
            t.Equal("stored secret still works", "pgtshared", t.Accepted("redirected logon after the upgrade", "pgtold", pw).Username);
            External();

            // accounts created by the old version count as managed
            PGina.Of(Plugin.LocalMachine).Set("ProtectExistingAccounts", true);
            t.Accepted("account from the old version with protection on", "pgtold", m_http.Add("pgtold", "pgtgroup"));
            t.Check("optional features work after the upgrade", PGina.Of(Plugin.LocalMachine).Items("ManagedAccounts").Contains(sid));

            t.Equal("uninstaller exit code", 0, PGina.Uninstall());
            Machine.RemoveTestAccounts();
        }

        // ---- logon ----

        private static void LocalLogon(TestRunner t)
        {
            string pw = Util.NewPassword();
            Machine.CreateUser("pgtlocal", pw);
            Machine.AddToGroup("pgtlocal", "pgtgroup");
            long events = Machine.EventMark();

            LogonResult r = t.Accepted("correct password", "pgtlocal", pw);
            t.Equal("user name", "pgtlocal", r.Username);
            t.Check("domain is this computer", string.Equals(r.Domain, Environment.MachineName, StringComparison.OrdinalIgnoreCase), r.Domain);
            t.Check("groups kept", Machine.InGroup("pgtlocal", "pgtgroup") && Machine.InGroup("pgtlocal", "Users"));
            t.Equal("service remembers the session", "pgtlocal", PipeClient.SessionUser(PipeClient.DefaultSession));
            t.Equal("spaces around the name are ignored", "pgtlocal", t.Accepted("padded name", "  pgtlocal ", pw).Username);
            t.Accepted("unlock", "pgtlocal", pw, PipeClient.ReasonUnlock);
            t.Accepted("credential dialog", "pgtlocal", pw, PipeClient.ReasonCredUI);
            t.Rejected("wrong password", "pgtlocal", "wrong-" + pw);
            t.Rejected("unknown user", "pgtnobody", pw);

            PGina.Global.Set("LastUsernameEnable", true);
            t.Accepted("logon with LastUsernameEnable", "pgtlocal", pw);
            t.Equal("last user name stored", "pgtlocal", PGina.Global.Text("LastUsername"));
            t.Equal("no audit events by default", 0, Machine.AuditEvents(events).Count);
        }

        private static void ExternalLogon(TestRunner t)
        {
            External();
            string pw = m_http.Add("pgtext", "Users", "pgtstaff");
            t.Rejected("wrong password", "pgtext", "nope", "wrong test password");
            t.Check("no account after a rejection", !Machine.UserExists("pgtext"));
            t.Accepted("first logon", "pgtext", pw);
            LocalUser u = Machine.User("pgtext");
            t.Require("account created", u != null);
            t.Equal("account marked", "pGina created", u.Description);
            t.Check("groups applied", Machine.InGroup("pgtext", "pgtstaff") && Machine.InGroup("pgtext", "Users"));
            t.Check("nothing cached by default", !PGina.Cached("pgtext"));

            string pw2 = m_http.Add("pgtext", "Users");
            t.Accepted("changed password on the server", "pgtext", pw2);
            t.Check("old password no longer valid", !Machine.Accepts("pgtext", pw));
            t.Check("removed group dropped", !Machine.InGroup("pgtext", "pgtstaff"));

            m_http.Down = true;
            t.Rejected("server down without offline logon", "pgtext", pw2);
        }

        // ---- audit ----

        private static void Audit(TestRunner t)
        {
            External(true);
            PGina.Global.Set("AuditEvents", true);
            string pw = m_http.Add("pgtaudit", "Users", "pgtstaff");

            long mark = Machine.EventMark();
            t.Accepted("logon", "pgtaudit", pw);
            AuditEvent e = Machine.LastAudit(mark);
            t.Equal("success event", 4100, e.Id);
            t.Equal("success is information", EventLogEntryType.Information, e.Type);
            t.Equal("user name", "pgtaudit", e.Field("User name"));
            t.Contains("account", "\\pgtaudit", e.Field("Account"));
            t.Equal("type", "Login", e.Field("Type"));
            t.Equal("session", PipeClient.DefaultSession.ToString(), e.Field("Session"));
            t.Contains("decided by", Plugin.HttpAuth, e.Field("Decided by"));
            t.Contains("groups", "pgtstaff", e.Field("Groups"));
            t.Check("no password in the event", !e.Text.Contains(pw));

            mark = Machine.EventMark();
            t.Rejected("wrong password", "pgtaudit", "secret-typo");
            e = Machine.LastAudit(mark);
            t.Equal("failure event", 4101, e.Id);
            t.Equal("failure is a warning", EventLogEntryType.Warning, e.Type);
            t.Equal("failure stage", "Authentication", e.Field("Stage"));
            t.Contains("failure message", "wrong test password", e.Field("Message"));
            t.Check("no password in the failure event", !e.Text.Contains("secret-typo"));

            mark = Machine.EventMark();
            t.Accepted("unlock", "pgtaudit", pw, PipeClient.ReasonUnlock);
            t.Equal("unlock type", "Unlock", Machine.LastAudit(mark).Field("Type"));

            PGina.Of(Plugin.LocalMachine).List("ProtectedAccounts", "pgtaudit");
            string pw2 = m_http.Add("pgtaudit", "Users");
            mark = Machine.EventMark();
            t.Rejected("denied by the gateway", "pgtaudit", pw2);
            e = Machine.LastAudit(mark);
            t.Equal("denial stage", "Gateway", e.Field("Stage"));
            t.Contains("denial decided by", Plugin.LocalMachine, e.Field("Decided by"));
            PGina.Of(Plugin.LocalMachine).Delete("ProtectedAccounts");
            m_http.Set("pgtaudit", pw, "Users");

            mark = Machine.EventMark();
            PipeClient.ChangePassword("pgtaudit", "wrong", Util.NewPassword());
            t.Equal("failed change event", 4111, Machine.LastAudit(mark).Id);
            mark = Machine.EventMark();
            string pw3 = Util.NewPassword();
            LogonResult c = PipeClient.ChangePassword("pgtaudit", pw, pw3);
            t.Check("password changed", c.Success, c.Message);
            e = Machine.LastAudit(mark);
            t.Equal("change event", 4110, e.Id);
            t.Check("no passwords in the change event", !e.Text.Contains(pw) && !e.Text.Contains(pw3));
        }

        // ---- offline logon ----

        private static void Offline(TestRunner t)
        {
            External();
            PGina.Global.Set("OfflineLogon", true).Set("AuditEvents", true);
            string pw = m_http.Add("pgtoff", "Users", "pgtstaff");
            string other = m_http.Add("pgtnever", "Users");

            t.Accepted("online logon", "pgtoff", pw);
            t.Require("credentials cached", PGina.Cached("pgtoff"));
            t.Check("password not stored in clear text", !PGina.CachedText("pgtoff").Contains(pw) &&
                !Encoding.UTF8.GetString(PGina.CachedBytes("pgtoff")).Contains(pw));

            // a typo while online keeps the entry
            t.Rejected("typo while online", "pgtoff", "typo");
            t.Check("entry kept after a typo", PGina.Cached("pgtoff"));

            // the cache survives a restart of the service, which also drops the plugin's memory
            PGina.RestartService();
            Machine.RemoveFromGroup("pgtoff", "pgtstaff");
            m_http.Down = true;
            t.Rejected("wrong password offline", "pgtoff", "typo", "doesn't match");
            t.Rejected("unknown user offline", "pgtnever", other);
            long mark = Machine.EventMark();
            t.Accepted("offline logon", "pgtoff", pw);
            t.Check("cached groups restored", Machine.InGroup("pgtoff", "pgtstaff"));
            AuditEvent e = Machine.LastAudit(mark);
            t.Equal("offline audit event", 4102, e.Id);
            t.Contains("offline event names the plugin", Plugin.HttpAuth, e.Field("Decided by"));
            t.Accepted("user name in other case", "PGTOFF", pw);

            // no server listening at all
            PGina.Of(Plugin.HttpAuth).Set("Loginserver", "http://127.0.0.1:9/login");
            t.Accepted("offline logon when the connection fails", "pgtoff", pw);

            PGina.Global.Set("OfflineLogon", false);
            t.Rejected("no offline logon after turning it off", "pgtoff", pw);
        }

        private static void OfflineRemoval(TestRunner t)
        {
            External(true);
            PGina.Global.Set("OfflineLogon", true).Set("OfflineLogonDays", 3);
            string pw = m_http.Add("pgtexp", "Users");

            t.Accepted("online logon", "pgtexp", pw);
            PGina.AgeCache("pgtexp", 2);
            m_http.Down = true;
            t.Accepted("entry within its lifetime", "pgtexp", pw);
            PGina.AgeCache("pgtexp", 4);
            t.Rejected("expired entry", "pgtexp", pw, "has expired");
            t.Check("expired entry deleted", !PGina.Cached("pgtexp"));

            m_http.Down = false;
            t.Accepted("online logon renews the entry", "pgtexp", pw);
            m_http.Disable("pgtexp");
            t.Rejected("server rejects the cached password", "pgtexp", pw, "test user disabled");
            t.Check("entry deleted after the rejection", !PGina.Cached("pgtexp"));
            m_http.Down = true;
            t.Rejected("no offline logon after the rejection", "pgtexp", pw);

            m_http.Down = false;
            m_http.Set("pgtexp", pw, "Users");
            t.Accepted("online logon again", "pgtexp", pw);
            PGina.Of(Plugin.LocalMachine).Set("AuthzLocalAdminsOnly", true);
            PGina.Enable(PGina.Use().Auth(Plugin.HttpAuth).Authz(Plugin.LocalMachine).Gateway(Plugin.HttpAuth, Plugin.LocalMachine));
            t.Rejected("authorization denied", "pgtexp", pw, "denying access");
            t.Check("entry deleted after the denial", !PGina.Cached("pgtexp"));

            External(true);
            t.Accepted("online logon once more", "pgtexp", pw);
            string pw2 = Util.NewPassword();
            LogonResult c = PipeClient.ChangePassword("pgtexp", pw, pw2);
            t.Check("password changed", c.Success, c.Message);
            t.Check("entry deleted after the password change", !PGina.Cached("pgtexp"));
            m_http.Down = true;
            t.Rejected("old password doesn't work offline", "pgtexp", pw);
        }

        // ---- account protection ----

        private static void Protection(TestRunner t)
        {
            External();
            Settings lm = PGina.Of(Plugin.LocalMachine);
            string local = Util.NewPassword();
            Machine.CreateUser("pgtadmin", local, "local administrator");
            Machine.AddToGroup("pgtadmin", "Administrators");
            string external = m_http.Add("pgtadmin", "Users");

            lm.Set("ProtectExistingAccounts", true);
            t.Rejected("takeover of an existing account", "pgtadmin", external, Protected);
            t.Check("local password unchanged", Machine.Accepts("pgtadmin", local));
            t.Check("groups unchanged", Machine.InGroup("pgtadmin", "Administrators"));

            m_http.Set("pgtadmin", local, "pgtstaff");
            t.Accepted("existing account with its local password", "pgtadmin", local);
            t.Check("account left unchanged", Machine.InGroup("pgtadmin", "Administrators") && !Machine.InGroup("pgtadmin", "pgtstaff"));

            string pw = m_http.Add("pgtnew", "Users");
            t.Accepted("new account", "pgtnew", pw);
            t.Check("new account remembered", PGina.Of(Plugin.LocalMachine).Items("ManagedAccounts").Contains(Machine.Sid("pgtnew")));
            Machine.SetDescription("pgtnew", "edited");
            t.Accepted("managed account without the marker", "pgtnew", m_http.Add("pgtnew", "Users"));

            lm.List("AllowedExistingAccounts", "pgtadm*");
            m_http.Set("pgtadmin", external, "Users");
            t.Accepted("allowed existing account", "pgtadmin", external);
            t.Check("allowed account updated", !Machine.InGroup("pgtadmin", "Administrators"));

            lm.Set("ProtectExistingAccounts", false).List("ProtectedAccounts", "pgtnew", "pgtsvc_*");
            string current = m_http.PasswordOf("pgtnew");
            t.Rejected("protected account", "pgtnew", m_http.Add("pgtnew", "Users"), Protected);
            t.Check("protected password unchanged", Machine.Accepts("pgtnew", current));
            m_http.Set("pgtnew", current, "Users");
            t.Accepted("protected account with its local password", "pgtnew", current);
            t.Rejected("protected name without an account", "pgtsvc_backup", m_http.Add("pgtsvc_backup", "Users"), Protected);
            t.Check("no account created", !Machine.UserExists("pgtsvc_backup"));

            lm.List("ProtectedAccounts", Machine.Sid("pgtnew"));
            t.Rejected("account protected by SID", "pgtnew", m_http.Add("pgtnew", "Users"), Protected);

            lm.Delete("ProtectedAccounts");
            t.Accepted("takeover with protection off", "pgtnew", m_http.PasswordOf("pgtnew"));
        }

        private static void Passwords(TestRunner t)
        {
            External();
            Settings lm = PGina.Of(Plugin.LocalMachine);
            string pw = m_http.Add("pgtkeep", "Users");
            t.Accepted("first logon", "pgtkeep", pw);
            lm.Set("KeepUnchangedPassword", true);
            Thread.Sleep(3000);
            long mark = PGina.LogMark();
            t.Accepted("same password", "pgtkeep", pw);
            t.Check("reset skipped", PGina.Logged(mark, "is unchanged, not resetting it"));
            t.Check("password age kept", Machine.User("pgtkeep").PasswordAge >= 3, "age " + Machine.User("pgtkeep").PasswordAge);
            t.Accepted("changed password is still applied", "pgtkeep", m_http.Add("pgtkeep", "Users"));
            lm.Delete("KeepUnchangedPassword");

            lm.Set("ScramblePasswords", true).Set("SecureRandomPasswords", true).Set("BackgroundTimerSeconds", 2);
            string a = m_http.Add("pgtscramble", "Users"), b = m_http.Add("pgtspared", "Users");
            t.Accepted("logon with scrambling", "pgtscramble", a);
            t.Accepted("second logon with scrambling", "pgtspared", b);
            string[] tasks = lm.Items("CleanupUsers");
            t.Require("cleanup scheduled", tasks.Length == 2, string.Join(" ", tasks));
            lm.List("ProtectedAccounts", "pgtspared");
            // the cleanup waits 30 seconds; move the tasks into the past
            lm.List("CleanupUsers", tasks.Select(s =>
            {
                string[] p = s.Split(new[] { "|@|" }, StringSplitOptions.None);
                return p[0] + "|@|" + DateTime.Now.AddMinutes(-5).ToBinary() + "|@|" + p[2];
            }).ToArray());
            PGina.RestartService();
            t.WaitFor("cleanup finished", () => lm.Items("CleanupUsers").Length == 0, 40);
            t.Check("password scrambled", !Machine.Accepts("pgtscramble", a));
            t.Check("account protected meanwhile was spared", Machine.Accepts("pgtspared", b));
        }

        // ---- password change ----

        private static void ChangePassword(TestRunner t)
        {
            PGina.Enable(PGina.Use().Auth(Plugin.LocalMachine).Gateway(Plugin.LocalMachine).ChangePassword(Plugin.LocalMachine));
            string pw = Util.NewPassword(), pw2 = Util.NewPassword();
            Machine.CreateUser("pgtchange", pw);

            LogonResult r = PipeClient.ChangePassword("pgtchange", "wrong", pw2);
            t.Check("wrong old password refused", !r.Success, r.Message);
            t.Check("password unchanged", Machine.Accepts("pgtchange", pw));
            r = PipeClient.ChangePassword("pgtchange", pw, pw2);
            t.Check("local password changed", r.Success, r.Message);
            t.Check("new password works", Machine.Accepts("pgtchange", pw2));
            t.Check("old password doesn't work", !Machine.Accepts("pgtchange", pw));
            t.Accepted("logon with the new password", "pgtchange", pw2);

            External(true);
            string a = m_http.Add("pgtboth", "Users"), b = Util.NewPassword();
            t.Accepted("external logon", "pgtboth", a);
            r = PipeClient.ChangePassword("pgtboth", a, b);
            t.Check("external and local password changed", r.Success, r.Message);
            t.Check("changed on the server", m_http.PasswordOf("pgtboth") == b);
            t.Check("changed locally", Machine.Accepts("pgtboth", b));
            t.Accepted("logon after the change", "pgtboth", b);
        }

        // ---- /CONFIG= with secrets ----

        private static void ConfigInstall(TestRunner t)
        {
            string shared = Util.NewPassword();
            Machine.CreateUser("pgtkiosk", shared);
            m_http.Configure();
            string pw = m_http.Add("pgtvisitor", "Users");
            PGina.Of(Plugin.SingleUser).Set("Username", "pgtkiosk").Secret("Password", shared);
            PGina.Global.Set("AuditEvents", true).Set("OfflineLogon", true).Set("OfflineLogonDays", 7);
            External();
            t.Accepted("logon before the export", "pgtvisitor", pw);
            t.Check("cache entry exists before the export", PGina.Cached("pgtvisitor"));
            PGina.Enable(PGina.Use().Auth(Plugin.HttpAuth).Gateway(Plugin.SingleUser));

            string file = Path.Combine(Program.WorkDir, "deploy config.xml");
            string pass = Program.WorkFile("pass.txt", "deployment passphrase 1");
            string wrong = Program.WorkFile("wrong.txt", "another passphrase 2");
            ProcessResult x = PGina.InstallUtil("export-config", file, "--passphrase-file", pass);
            t.Require("export-config", x.ExitCode == 0, x.Output);
            string xml = File.ReadAllText(file);
            t.Check("secret not readable in the file", !xml.Contains(shared) && !xml.Contains(Convert.ToBase64String(Encoding.UTF8.GetBytes(shared))));
            t.Check("secret included in protected form", XDocument.Parse(xml).Descendants("value")
                .Any(v => (string)v.Attribute("name") == "Password" && (string)v.Attribute("secret") == "true"));
            t.Check("offline cache not exported", !xml.Contains(PGina.CacheKey));

            string tampered = Program.WorkFile("tampered.xml", xml.Replace(">pgtkiosk<", ">pgtadmin<"));
            t.Equal("modified file rejected", 3, PGina.InstallUtil("check-config", tampered, "--passphrase-file", pass).ExitCode);

            t.Equal("uninstaller exit code", 0, PGina.Uninstall());
            t.Check("configuration removed", PGina.Global.Get("OfflineLogonDays") == null);
            string config = "/CONFIG=\"" + file + "\" /CONFIGPASSFILE=";
            t.Equal("install with a wrong passphrase fails", 3, PGina.Install(Program.Installer, config + "\"" + wrong + "\""));
            t.Check("no service after the failed install", !PGina.ServiceExists());

            Install(t, Program.Installer, config + "\"" + pass + "\"");
            t.Check("secret restored", PGina.Of(Plugin.SingleUser).SecretText("Password") == shared);
            t.Equal("setting restored", "7", PGina.Global.Text("OfflineLogonDays"));
            t.Check("offline cache empty", !PGina.Cached("pgtvisitor"));
            long mark = Machine.EventMark();
            t.Equal("logon uses the restored secret", "pgtkiosk", t.Accepted("logon after the install", "pgtvisitor", pw).Username);
            t.Contains("audit events active", "\\pgtkiosk", Machine.LastAudit(mark).Field("Account"));
            t.Equal("final uninstaller exit code", 0, PGina.Uninstall());
        }
    }
}
