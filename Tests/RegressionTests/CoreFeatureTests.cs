using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;

using Microsoft.Win32;

namespace pGina.RegressionTests
{
    /// <summary>
    /// Optional features of the core (pGina Plus 1.1.0).  Settings and the offline
    /// cache are kept in memory.
    /// </summary>
    static class CoreFeatureTests
    {
        static Dictionary<string, object> UseTestSettings()
        {
            Dictionary<string, object> s = new Dictionary<string, object>();
            R.Set(R.Core("Settings"), "TestOverrides", s);
            return s;
        }

        // ------------------------------------------------------------------ defaults

        public static void RunDefaults(TestRunner t)
        {
            UseTestSettings();
            t.Equal("offline logon is off", false, R.Get<bool>(R.Core("OfflineLogonCache"), "Enabled"));
            t.Equal("audit events are off", false, R.Get<bool>(R.Core("AuditLog"), "Enabled"));
            t.Equal("service restart is off", false, R.Get<bool>(R.Core("ServiceRecovery"), "Enabled"));
            t.Equal("modern TLS is off", false, R.Get<bool>(R.Shared("Settings.TlsPolicy"), "Enabled"));
            t.Check("no offline session while disabled", R.Call(R.Core("OfflineLogonSession"), "Begin", NewSession("u", "p")) == null, "session created");

            string source = File.ReadAllText(Program.RepoPath(@"pGina\src\Core\Settings.cs"));
            foreach (string name in new[] { "UseSystemDefaultTls", "OfflineLogon", "AuditEvents", "LogRotation", "ServiceAutoRestart" })
                t.Check(name + " defaults to false", source.Contains("SetDefault(\"" + name + "\", false)"), "default missing");
        }

        // ------------------------------------------------------------------ crypto

        public static void RunCrypto(TestRunner t)
        {
            Type c = R.Core("Crypto");
            byte[] pw = Encoding.ASCII.GetBytes("password"), salt = Encoding.ASCII.GetBytes("salt");
            t.Equal("PBKDF2-SHA256, 1 iteration", "120fb6cffcf8b32c43e7225256c4f837a86548c92ccc35480805987cb70be17b", R.Hex(R.Call<byte[]>(c, "Pbkdf2Sha256", pw, salt, 1, 32)));
            t.Equal("PBKDF2-SHA256, 4096 iterations", "c5e478d59288c841aa530db6845c4c8d962893a001ce4e11a4963873aa98134a", R.Hex(R.Call<byte[]>(c, "Pbkdf2Sha256", pw, salt, 4096, 32)));
            t.Equal("PBKDF2-SHA256, two blocks", "348c89dbcbd32b2f32d814b8116e84cf2b17347ebc1800181c4e2a1fb8dd53e1c635518c7dac47e9",
                R.Hex(R.Call<byte[]>(c, "Pbkdf2Sha256", Encoding.ASCII.GetBytes("passwordPASSWORDpassword"), Encoding.ASCII.GetBytes("saltSALTsaltSALTsaltSALTsaltSALTsalt"), 4096, 40)));
        }

        // ------------------------------------------------------------------ TLS

        public static void RunTls(TestRunner t)
        {
            if (R.Call<int>(R.Shared("Settings.TlsPolicy"), "GetFrameworkRelease") < 460798)
            {
                t.Info("skipped: needs .NET Framework 4.7");
                return;
            }
            // as in the service: applied before .NET reads its TLS defaults
            CheckTls(t, false);

            // applied later in a running process: needs a second process
            ProcessStartInfo psi = new ProcessStartInfo(typeof(Program).Assembly.Location, "--root \"" + Program.Root.TrimEnd('\\') + "\" --late-tls");
            psi.UseShellExecute = false;
            psi.RedirectStandardOutput = true;
            using (Process p = Process.Start(psi))
            {
                string output = p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                t.Check("modern TLS applied in a running process", p.ExitCode == 0, output);
            }
        }

        public static void CheckTls(TestRunner t, bool late)
        {
            Type tls = R.Shared("Settings.TlsPolicy");
            if (late) GC.KeepAlive(ServicePointManager.SecurityProtocol);
            string result = R.Call<string>(tls, "Apply");
            t.Check("modern TLS applies", R.Get<bool>(tls, "Enabled"), result);
            int chosen = (int)ServicePointManager.SecurityProtocol;
            if (late) t.Check("TLS 1.2 offered", chosen == 0 || (chosen & 3072) != 0, result);
            else t.Equal("Windows chooses the protocol", 0, chosen);

            // A handshake against a server that only speaks TLS 1.2 proves that the
            // SslStream wrapper offers it.
            X509Certificate2 cert = TestCertificate();
            if (cert == null) { t.Info("handshake skipped on this runtime"); return; }
            using (cert as IDisposable)
            {
                TcpListener l = new TcpListener(IPAddress.Loopback, 0);
                l.Start();
                Exception serverError = null;
                Thread server = new Thread(() =>
                {
                    try
                    {
                        using (TcpClient c = l.AcceptTcpClient())
                        using (SslStream s = new SslStream(c.GetStream()))
                        {
                            s.AuthenticateAsServer(cert, false, (System.Security.Authentication.SslProtocols)3072, false);
                            s.WriteByte(42);
                            s.Flush();
                            s.ReadByte();
                        }
                    }
                    catch (Exception e) { serverError = e; }
                });
                server.IsBackground = true;
                server.Start();
                try
                {
                    using (TcpClient c = new TcpClient("127.0.0.1", ((IPEndPoint)l.LocalEndpoint).Port))
                    using (SslStream s = new SslStream(c.GetStream(), false, (a, b, d, e) => true))
                    {
                        c.ReceiveTimeout = 10000;
                        R.Call(tls, "AuthenticateAsClient", s, "localhost");
                        t.Equal("TLS 1.2 negotiated", 3072, (int)s.SslProtocol);
                        t.Equal("data received", 42, s.ReadByte());
                        s.WriteByte(1);
                    }
                }
                catch (Exception e)
                {
                    server.Join(1000);
                    t.Fail("TLS handshake", (e.InnerException ?? e) + (serverError == null ? "" : "\nserver: " + serverError.Message));
                }
                finally { l.Stop(); }
            }
        }

        internal static X509Certificate2 TestCertificate()
        {
            Type reqType = typeof(System.Security.Cryptography.CngKey).Assembly.GetType("System.Security.Cryptography.X509Certificates.CertificateRequest");
            if (reqType == null) return null;
            Type pad = typeof(RSA).Assembly.GetType("System.Security.Cryptography.RSASignaturePadding");
            Type hash = typeof(RSA).Assembly.GetType("System.Security.Cryptography.HashAlgorithmName");
            using (RSA rsa = RSA.Create())
            {
                object req = R.New(reqType, "CN=localhost", rsa, Activator.CreateInstance(hash, "SHA256"), R.Get(pad, "Pkcs1"));
                X509Certificate2 c = R.Call<X509Certificate2>(req, "CreateSelfSigned", DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(1));
                // SChannel needs a persisted key
                return new X509Certificate2(c.Export(X509ContentType.Pfx, "x"), "x");
            }
        }

        // ------------------------------------------------------------------ log rotation, recovery

        public static void RunOperations(TestRunner t)
        {
            Type rot = R.Shared("Logging.LogRotation");
            string dir = Path.Combine(Path.GetTempPath(), "pgina-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string log = Path.Combine(dir, "app_log.txt");
                t.Equal("rotated name", Path.Combine(dir, "app_log.2.txt"), R.Call<string>(rot, "RotatedName", log, 2));
                for (int i = 1; i <= 5; i++)
                {
                    File.WriteAllText(log, "gen" + i);
                    R.Call(rot, "Rotate", log, 3);
                }
                t.Equal("newest rotated file", "gen5", File.ReadAllText(Path.Combine(dir, "app_log.1.txt")));
                t.Equal("oldest kept file", "gen3", File.ReadAllText(Path.Combine(dir, "app_log.3.txt")));
                t.Equal("number of kept files", 3, Directory.GetFiles(dir).Length);
                File.WriteAllText(log, "gen6");
                R.Call(rot, "Rotate", log, 2);
                t.Equal("surplus files removed", 2, Directory.GetFiles(dir).Length);
                foreach (string f in Directory.GetFiles(dir)) File.Delete(f);

                // the shipped log4net.config, with only the file appender active
                var l4n = Program.LoadCore("log4net.dll");
                string config = File.ReadAllText(Program.RepoPath(@"pGina\src\Shared\log4net.config"))
                    .Replace(@"log\%property{AppName}_log.txt", log);
                config = System.Text.RegularExpressions.Regex.Replace(config, "<appender-ref ref=\"(?!bigfile)[^\"]+\" />", "");
                Action configure = () => R.Call(l4n.GetType("log4net.Config.XmlConfigurator", true), "Configure", new MemoryStream(Encoding.UTF8.GetBytes(config)));
                configure();
                t.Check("rotation wraps the appender", R.Call<bool>(rot, "Enable", 2000L, 2), "not enabled");
                configure(); // log4net reloads an edited configuration
                object logger = R.Call(l4n.GetType("log4net.LogManager", true), "GetLogger", "test");
                var info = l4n.GetType("log4net.ILog", true).GetMethod("Info", new[] { typeof(object) });
                for (int i = 0; i < 400; i++) info.Invoke(logger, new object[] { "message number " + i });
                t.Check("appender rotated the file", File.Exists(Path.Combine(dir, "app_log.1.txt")), "no rotated file");
                t.Check("appender limits the files", Directory.GetFiles(dir).Length <= 3, Directory.GetFiles(dir).Length + " files");
                t.Equal("GetLogFile still finds the log", log, R.Call<string>(R.Shared("Logging.Logging"), "GetLogFile"));
                R.Call(l4n.GetType("log4net.LogManager", true), "Shutdown");
                R.Call(l4n.GetType("log4net.LogManager", true), "ResetConfiguration");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }

            Type rec = R.Core("ServiceRecovery");
            t.Equal("recovery arguments", "failure pGina reset= 86400 actions= restart/10000/restart/10000/restart/60000", R.Call<string>(rec, "BuildArguments", true, 10));
            t.Equal("recovery removal", "failure pGina reset= 0 actions= \"\"", R.Call<string>(rec, "BuildArguments", false, 10));
        }

        // ------------------------------------------------------------------ helpers for sessions

        static object NewSession(string user, string password)
        {
            object props = R.New(R.Shared("Types.SessionProperties"), Guid.NewGuid());
            object u = R.New(R.Shared("Types.UserInformation"));
            R.Set(u, "Username", user);
            R.Set(u, "Password", password);
            R.Call(props, "AddTrackedObject", u.GetType().ToString(), u);
            object info = R.New(R.Shared("Types.PluginActivityInformation"));
            R.Call(props, "AddTrackedObject", info.GetType().ToString(), info);
            return props;
        }

        static object User(object props) { return R.Call(props, "GetTrackedObject", R.Shared("Types.UserInformation").ToString()); }
        static object Activity(object props) { return R.Call(props, "GetTrackedObject", R.Shared("Types.PluginActivityInformation").ToString()); }

        static object Result(bool ok, string msg = null)
        {
            object r = Activator.CreateInstance(R.Shared("Types.BooleanResult"));
            R.Set(r, "Success", ok);
            R.Set(r, "Message", msg);
            return r;
        }

        static bool Ok(object r) { return R.Get<bool>(r, "Success"); }

        static void AddGroup(object user, string name)
        {
            object g = R.New(R.Shared("Types.GroupInformation"));
            R.Set(g, "Name", name);
            R.Call(user, "AddGroup", g);
        }

        static string Groups(object user)
        {
            return string.Join(",", R.Get<IList>(user, "Groups").Cast<object>().Select(g => R.Get<string>(g, "Name")).ToArray());
        }

        class Fake
        {
            public Guid Id = Guid.NewGuid();
            public object Plugin;
            public string Mode = "accept"; // accept, reject, down, throw
            public string Password = "secret";
            public bool Authorize = true;
            public bool AuthzDown = false;
            public bool AuthzRan = false;
            public string Group = "Staff";
            public bool ChangePassword = false;

            public Fake(bool server)
            {
                List<Type> itf = new List<Type> { R.Shared("Interfaces.IPluginAuthentication"), R.Shared("Interfaces.IPluginAuthorization"), R.Shared("Interfaces.IPluginAuthenticationGateway") };
                if (server) itf.Add(R.Shared("Types.IReportsServerAvailability"));
                Plugin = R.Implement(itf.ToArray(), Handle);
            }

            void Down(object props) { R.Call(R.Shared("Types.ServerAvailability"), "ReportUnavailable", props, Id); }

            object Handle(string method, object[] a)
            {
                switch (method)
                {
                    case "get_Uuid": return Id;
                    case "get_Name": return "Fake";
                    case "AuthenticateUser":
                        {
                            object u = User(a[0]);
                            if (Mode == "down") { Down(a[0]); return Result(false, "down"); }
                            if (Mode == "throw") { Down(a[0]); throw new IOException("down"); }
                            if (Mode == "reject" || R.Get<string>(u, "Password") != Password) return Result(false, "wrong");
                            R.Set(u, "Email", "u@example.org");
                            R.Set(u, "usri4_max_storage", 1234u);
                            return Result(true);
                        }
                    case "AuthorizeUser":
                        AuthzRan = true;
                        if (AuthzDown) { Down(a[0]); return Result(false, "down"); }
                        return Result(Authorize, Authorize ? null : "denied");
                    case "AuthenticatedUserGateway":
                        if (Group != null) AddGroup(User(a[0]), Group);
                        if (ChangePassword) R.Set(User(a[0]), "Password", "other");
                        return Result(true);
                }
                return null;
            }
        }

        class Outcome { public bool Ok, Offline; public string Message, Groups, Email; public uint Storage; public object Props; }

        /// <summary>Runs the stages like PluginDriver does.</summary>
        static Outcome Logon(string user, string password, Fake[] auth, Fake[] authz, Fake[] gateway)
        {
            object props = NewSession(user, password);
            object s = R.Call(R.Core("OfflineLogonSession"), "Begin", props);
            bool ok = false;
            string msg = null;
            foreach (Fake f in auth)
            {
                try
                {
                    object r = R.Call(s, "Authenticate", f.Plugin);
                    R.Call(Activity(props), "AddAuthenticateResult", f.Id, r);
                    if (Ok(r)) ok = true; else msg = R.Get<string>(r, "Message");
                }
                catch { msg = "exception"; }
            }
            object[] args = { Result(ok, msg) };
            if (R.Call<bool>(s, "TryOfflineAuthentication", args)) ok = true;
            msg = R.Get<string>(args[0], "Message");

            Type funcType = typeof(Func<>).MakeGenericType(R.Shared("Types.BooleanResult"));
            foreach (var stage in new[] { Tuple.Create("authz", "AuthorizeUser", authz), Tuple.Create("gateway", "AuthenticatedUserGateway", gateway) })
            {
                foreach (Fake f in stage.Item3)
                {
                    if (!ok) break;
                    object p = f.Plugin;
                    string m = stage.Item2;
                    Delegate run = R.Adapt(funcType, x => p.GetType().GetMethod(m).Invoke(p, new[] { props }));
                    try
                    {
                        object r = R.Call(s, "RunStep", stage.Item1, p, run);
                        ok = Ok(r);
                        msg = R.Get<string>(r, "Message");
                    }
                    catch { ok = false; }
                }
            }
            R.Call(s, "Complete", ok);
            object u = User(props);
            return new Outcome
            {
                Ok = ok, Message = msg, Props = props, Groups = Groups(u), Email = R.Get<string>(u, "Email"),
                Storage = R.Get<uint>(u, "usri4_max_storage"),
                Offline = R.Call<bool>(R.Shared("Types.ServerAvailability"), "IsOfflineLogon", props)
            };
        }

        // ------------------------------------------------------------------ offline logon

        public static void RunOffline(TestRunner t)
        {
            var settings = UseTestSettings();
            settings["OfflineLogon"] = true;
            settings["OfflineLogonDays"] = 14;
            Type cache = R.Core("OfflineLogonCache");
            object store = R.New(R.Core("MemoryOfflineStore"));
            R.Set(cache, "Store", store);
            R.Set(R.Core("OfflineLogonSession"), "Iterations", 1000);

            Fake srv = new Fake(true);
            Fake local = new Fake(false) { Group = "Users", Mode = "reject" };
            Fake[] none = new Fake[0];
            Func<string, Outcome> logon = pw => Logon("alice", pw, new[] { srv }, new[] { srv }, new[] { srv, local });

            srv.Mode = "down";
            t.Check("no offline logon without cache", !logon("secret").Ok, "accepted");

            srv.Mode = "accept";
            Outcome o = logon("secret");
            t.Check("online logon", o.Ok && !o.Offline, o.Message);
            t.Equal("one user cached", 1, R.Get<int>(cache, "Count"));
            string name = R.Call<string[]>(store, "Names")[0];
            t.Check("user name not visible in the cache", !name.Contains("alice"), name);
            string xml = R.Call<string>(R.Call(cache, "Load", "alice"), "ToXml");
            t.Check("password not stored", !xml.Contains("secret"), xml);

            srv.Mode = "down";
            srv.AuthzRan = false;
            o = logon("secret");
            t.Check("offline logon", o.Ok && o.Offline, o.Message);
            t.Equal("groups restored", "Staff,Users", o.Groups);
            t.Equal("attributes restored", "u@example.org", o.Email);
            t.Equal("numeric attributes restored", 1234u, o.Storage);
            t.Check("unreachable authorization not called again", !srv.AuthzRan, "called");
            t.Check("later plugins see the plugin as successful", Ok(R.Call(Activity(o.Props), "GetAuthenticationResult", srv.Id)), "not marked");

            o = Logon("ALICE", "secret", new[] { srv }, new[] { srv }, new[] { srv, local });
            t.Check("user name is case-insensitive", o.Ok && o.Offline, o.Message);

            o = logon("wrong");
            t.Check("wrong password refused offline", !o.Ok && o.Message.Contains("cached"), o.Message);

            srv.Mode = "throw";
            o = logon("secret");
            t.Check("offline logon after an exception", o.Ok && o.Offline, o.Message);
            srv.Mode = "down";

            Fake added = new Fake(true) { AuthzDown = true };
            o = Logon("alice", "secret", new[] { srv }, new[] { srv, added }, none);
            t.Check("authorization added later blocks offline logon", !o.Ok, "accepted");

            Fake other = new Fake(true) { Mode = "down" };
            o = Logon("alice", "secret", new[] { other }, none, none);
            t.Check("another unreachable plugin doesn't unlock the cache", !o.Ok, "accepted");

            // Local Machine accepted while the server is down
            local.Mode = "accept";
            o = Logon("alice", "secret", new[] { local, srv }, new[] { srv }, new[] { srv, local });
            t.Check("offline mode also with a local fallback", o.Ok && o.Offline && o.Groups == "Staff,Users", o.Groups);
            local.Password = "localpw";
            o = Logon("alice", "localpw", new[] { local, srv }, none, none);
            t.Check("local fallback keeps working with another password", o.Ok && !o.Offline, o.Message);
            local.Mode = "reject";
            local.Password = "secret";

            // a wrong password online keeps the cache
            srv.Mode = "accept";
            t.Check("wrong password online", !logon("typo").Ok, "accepted");
            t.Equal("typo keeps the cache", 1, R.Get<int>(cache, "Count"));

            // authorization server down during an online logon keeps the cache
            srv.AuthzDown = true;
            t.Check("authorization unavailable", !logon("secret").Ok, "accepted");
            t.Equal("outage keeps the cache", 1, R.Get<int>(cache, "Count"));
            srv.AuthzDown = false;

            // expiry
            object entry = R.Call(cache, "Load", "alice");
            R.Set(entry, "CreatedUtc", DateTime.UtcNow.AddDays(-13));
            R.Call(cache, "Save", entry);
            srv.Mode = "down";
            t.Check("valid within the expiry", logon("secret").Ok, "refused");
            t.Check("offline logon doesn't extend the expiry", R.Get<DateTime>(R.Call(cache, "Load", "alice"), "CreatedUtc") < DateTime.UtcNow.AddDays(-12), "extended");
            settings["OfflineLogonDays"] = 7;
            o = logon("secret");
            t.Check("expired", !o.Ok && o.Message.Contains("expired"), o.Message);
            t.Equal("expired entry removed", 0, R.Get<int>(cache, "Count"));
            R.Set(entry, "CreatedUtc", DateTime.UtcNow.AddDays(2));
            t.Check("entry from the future is invalid", R.Call<bool>(entry, "IsExpired", DateTime.UtcNow, 14), "valid");

            // revocation
            srv.Mode = "accept";
            logon("secret");
            srv.Mode = "reject";
            logon("secret");
            t.Equal("rejected password removed", 0, R.Get<int>(cache, "Count"));

            srv.Mode = "accept";
            logon("secret");
            srv.Authorize = false;
            logon("secret");
            t.Equal("denied user removed", 0, R.Get<int>(cache, "Count"));
            srv.Authorize = true;

            logon("secret");
            R.Call(cache, "Forget", "Alice");
            t.Equal("Forget removes the user", 0, R.Get<int>(cache, "Count"));

            srv.ChangePassword = true;
            logon("secret");
            t.Equal("replaced passwords aren't cached", 0, R.Get<int>(cache, "Count"));
            srv.ChangePassword = false;

            logon("secret");
            R.Call(cache, "Clear");
            t.Equal("Clear empties the cache", 0, R.Get<int>(cache, "Count"));
        }

        // ------------------------------------------------------------------ audit

        public static void RunAudit(TestRunner t)
        {
            var settings = UseTestSettings();
            Type audit = R.Core("AuditLog");
            List<Tuple<int, EventLogEntryType, string>> events = new List<Tuple<int, EventLogEntryType, string>>();
            R.Set(audit, "Writer", (Action<int, EventLogEntryType, string>)((id, type, text) => events.Add(Tuple.Create(id, type, text))));

            R.Call(audit, "DirectLogon", "bob", false, null, null, "Login", 1, "x", "y");
            t.Equal("nothing written while disabled", 0, events.Count);

            settings["AuditEvents"] = true;
            object driver = R.New(R.Core("PluginDriver"));
            object user = R.Get(driver, "UserInformation");
            R.Set(user, "Username", "shared");
            R.Set(user, "Domain", "PC1");
            R.Set(user, "Password", "hunter2");
            AddGroup(user, "Staff");
            R.Set(R.Get(driver, "LogonInformation"), "Reason", "Login");
            Fake f = new Fake(true);
            object trace = R.New(R.Core("AuditTrace"));
            R.Call(trace, "Authentication", f.Plugin, true);
            R.Set(driver, "AuditTrace", trace);

            R.Call(audit, "Logon", driver, "bob", Result(true));
            t.Equal("success event", 4100, events[0].Item1);
            string e = events[0].Item3;
            t.Check("success fields", e.Contains("User name: bob") && e.Contains(@"Account: PC1\shared") && e.Contains("Decided by: Fake (" + f.Id) && e.Contains("Groups: Staff"), e);
            t.Check("no password in the event", !e.Contains("hunter2"), e);

            R.Call(R.Shared("Types.ServerAvailability"), "MarkOfflineLogon", R.Get(driver, "SessionProperties"));
            R.Call(audit, "Logon", driver, "bob", Result(true));
            t.Equal("offline event", 4102, events[1].Item1);

            R.Call(trace, "Step", "Authorization", f.Plugin, false);
            R.Call(audit, "Logon", driver, "bob\r\nAccount: forged", Result(false, "denied\nstack"));
            e = events[2].Item3;
            t.Check("failure event", events[2].Item1 == 4101 && events[2].Item2 == EventLogEntryType.Warning, e);
            t.Check("failure fields", e.Contains("Stage: Authorization") && e.Contains("Message: denied") && !e.Contains("stack"), e);
            t.Check("no forged lines", !e.Contains("\nAccount: forged"), e);

            R.Call(audit, "PasswordChange", "bob", "", true, null, null);
            R.Call(audit, "PasswordChange", "bob", "", false, null, "no");
            t.Check("password change events", events[3].Item1 == 4110 && events[4].Item1 == 4111, "");

            R.Set(audit, "Writer", (Action<int, EventLogEntryType, string>)((id, type, text) => { throw new InvalidOperationException("full"); }));
            t.Check("write errors are swallowed", R.Throws(() => R.Call(audit, "DirectLogon", "bob", true, "D", "bob", "Login", 1, "x", null)) == null, "threw");
        }

        // ------------------------------------------------------------------ configuration transfer

        static string Dpapi(string s) { return Convert.ToBase64String(ProtectedData.Protect(Encoding.Default.GetBytes(s), null, DataProtectionScope.LocalMachine)); }
        static string UnDpapi(string s) { return Encoding.Default.GetString(ProtectedData.Unprotect(Convert.FromBase64String(s), null, DataProtectionScope.LocalMachine)); }

        public static void RunTransfer(TestRunner t)
        {
            Type ct = R.Core("ConfigurationTransfer"), cv = R.Core("ConfigValue"), cr = R.Core("ConfigurationTransferResult");
            R.Set(ct, "Iterations", 1000);
            const string lm = @"Plugins\12fa152d-a2e3-4c8d-9535-5dcd49dfcb6d";
            const string su = @"Plugins\81f8034e-e278-4754-b10c-7066656de5b7";
            const string dm = @"Plugins\534eaabf-ab1f-4b0e-9b28-dc77f3494a78";
            const string pl = @"Plugins\00000000-0000-0000-0000-000000000001";

            IList values = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(cv));
            Action<string, string, RegistryValueKind, object> add = (k, n, kind, d) => values.Add(R.New(cv, k, n, kind, d));
            add("", "Motd", RegistryValueKind.String, "  Hello <&> \"wörld\"\t\nline2 ");
            add("", "Crlf", RegistryValueKind.String, "a\r\nb\u0001");
            add("", "Blank", RegistryValueKind.String, " ");
            add("", "Empty", RegistryValueKind.String, "");
            add("", "MaxClients", RegistryValueKind.DWord, 25);
            add("", "Big", RegistryValueKind.QWord, 1L << 40);
            add("", "Bin", RegistryValueKind.Binary, new byte[] { 0, 1, 255 });
            add("", "Exp", RegistryValueKind.ExpandString, @"%SystemRoot%\x");
            add("", "None", RegistryValueKind.MultiString, new string[0]);
            add("", "PluginDirectories", RegistryValueKind.MultiString, new[] { @"C:\pGina\Plugins\Core", @"D:\custom" });
            add("", "LastUsername", RegistryValueKind.String, "alice");
            add("", "notify_pass", RegistryValueKind.String, Dpapi(""));
            add(pl, "Password", RegistryValueKind.String, Dpapi("s3cr3t-value"));
            add(pl, "Embedded", RegistryValueKind.MultiString, new[] { "pre|" + Dpapi("inner-secret") + "|post", "plain" });
            add(dm, "Maps", RegistryValueKind.String, "[{\"Password\":\"drive-secret\"}]");
            add(lm, "CleanupUsers", RegistryValueKind.MultiString, new[] { "alice" });
            add(su, "Domain", RegistryValueKind.String, "SOURCEPC");

            Func<string, object, string> export = (pw, r) => R.Call<string>(ct, "ExportToString", values, pw, @"C:\pGina", "SOURCEPC", r);
            Func<string, string, Dictionary<string, object>> import = (xml, pw) =>
                R.Call<IList>(ct, "ImportFromString", xml, pw, @"E:\Apps\pGina", "TARGETPC", R.New(cr)).Cast<object>()
                    .ToDictionary(v => R.Get<string>(v, "Name"), v => R.Get(v, "Data"));

            object res = R.New(cr);
            string doc = export("correct horse", res);
            t.Equal("four secrets exported", 4, R.Get<int>(res, "Secrets"));
            t.Check("no secret in the file", !doc.Contains("s3cr3t") && !doc.Contains("drive-secret") && !doc.Contains("AQAAANCMnd8"), doc);

            var back = import(doc, "correct horse");
            foreach (object v in values)
            {
                string n = R.Get<string>(v, "Name");
                if (new[] { "Motd", "Crlf", "Blank", "Empty", "MaxClients", "Big", "Exp", "Maps" }.Contains(n))
                    t.Equal("round trip " + n, R.Get(v, "Data"), back[n]);
            }
            t.Equal("round trip binary", "0001ff", R.Hex((byte[])back["Bin"]));
            t.Equal("round trip empty list", 0, ((string[])back["None"]).Length);
            t.Equal("install dir rewritten", @"E:\Apps\pGina\Plugins\Core|D:\custom", string.Join("|", (string[])back["PluginDirectories"]));
            t.Equal("computer name rewritten", "TARGETPC", (string)back["Domain"]);
            t.Check("machine state left out", !back.ContainsKey("LastUsername") && !back.ContainsKey("CleanupUsers"), "present");
            t.Equal("secret round trip", "s3cr3t-value", UnDpapi((string)back["Password"]));
            t.Equal("empty secret round trip", "", UnDpapi((string)back["notify_pass"]));
            string[] emb = ((string[])back["Embedded"])[0].Split('|');
            t.Equal("embedded secret round trip", "pre|inner-secret|post", emb[0] + "|" + UnDpapi(emb[1]) + "|" + emb[2]);

            t.Check("wrong passphrase refused", R.Throws(() => import(doc, "wrong horse")) is CryptographicException, "accepted");
            t.Check("missing passphrase refused", R.Throws(() => import(doc, null)) is InvalidDataException, "accepted");
            t.Check("modified file refused", R.Throws(() => import(doc.Replace(">25<", ">26<"), "correct horse")) is CryptographicException, "accepted");
            t.Check("reindented file accepted", R.Throws(() => import(doc.Replace("\r\n  ", "\n"), "correct horse")) == null, "refused");
            t.Check("short passphrase refused", R.Throws(() => export("short", R.New(cr))) is ArgumentException, "accepted");

            res = R.New(cr);
            string open = export(null, res);
            t.Equal("secrets skipped without passphrase", 3, R.Get<List<string>>(res, "Skipped").Count);
            back = import(open, null);
            t.Check("no secrets without passphrase", !back.ContainsKey("Password") && !back.ContainsKey("Maps") && back.ContainsKey("notify_pass"), open);

            t.Check("foreign XML refused", R.Throws(() => import("<x/>", null)) is InvalidDataException, "accepted");
            t.Check("DTD refused", R.Throws(() => import("<!DOCTYPE a [<!ENTITY e \"x\">]><pGinaConfiguration version=\"1\"/>", null)) is InvalidDataException, "accepted");
            t.Check("newer format refused", R.Throws(() => import("<pGinaConfiguration version=\"99\"/>", null)) is InvalidDataException, "accepted");
        }

        // ------------------------------------------------------------------ health check

        static Guid Id(string field) { return R.Get<Guid>(R.Core("HealthCheck"), field); }

        static object Input()
        {
            object i = R.Call(R.Core("HealthInput"), "ForTest");
            R.Call(i, "AddPlugin", Id("LocalMachine"), "Local Machine", 8, false);
            return i;
        }

        static List<string> Check(object input) { return R.Call<IList>(R.Core("HealthCheck"), "Check", input).Cast<object>().Select(f => f.ToString()).ToList(); }

        static void Expect(TestRunner t, string name, object input, string text)
        {
            List<string> f = Check(input);
            t.Check(name, f.Any(x => x.Contains(text)) && !f.Any(x => x.Contains("could not be checked")), string.Join(" | ", f.ToArray()));
        }

        static object With(string plugin, int mask, params object[] kv)
        {
            object i = Input();
            R.Call(i, "AddPlugin", Id(plugin), plugin, mask, true);
            R.Call(i, "Set", Id("LocalMachine"), "ProtectExistingAccounts", "True");
            for (int k = 0; k < kv.Length; k += 2)
                R.Call(i, "Set", Id(plugin), kv[k], kv[k + 1]);
            return i;
        }

        public static void RunHealth(TestRunner t)
        {
            object i = R.Call(R.Core("HealthInput"), "ForTest");
            Expect(t, "no authentication", i, "[Error] General: No plugin");
            R.Call(i, "AddPlugin", Id("LocalMachine"), "Local Machine", 10, false);
            t.Equal("default setup is clean", "", string.Join(" | ", Check(i).ToArray()));

            Expect(t, "unverified SSH host key", With("Ssh", 2, "Host", "ssh.corp.test"), "[Warning] SSHAuth: The SSH host key isn't verified");
            Expect(t, "SSH verification without key", With("Ssh", 2, "Host", "ssh.corp.test", "VerifyHostKey", "True"), "neither a fingerprint");
            t.Equal("verified SSH is clean", "", string.Join(" | ", Check(With("Ssh", 2, "Host", "ssh.corp.test", "VerifyHostKey", "True", "HostKeyFingerprint", "SHA256:x")).ToArray()));
            t.Check("disabled plugins ignored", !Check(With("Ssh", 0, "Host", "ssh.corp.test")).Any(x => x.Contains("SSHAuth")), "checked");

            string[] host = { "ldap.corp.test" };
            Expect(t, "unencrypted LDAP", With("Ldap", 2, "LdapHost", host), "LDAP connection is unencrypted");
            Expect(t, "unverified LDAP certificate", With("Ldap", 2, "LdapHost", host, "EncryptionMethod", 2), "certificate of the LDAP server isn't verified");
            Expect(t, "empty LDAP passwords", With("Ldap", 2, "LdapHost", host, "AllowEmptyPasswords", "True"), "[Error] LDAP: Empty passwords");
            Expect(t, "LDAP default host", With("Ldap", 2, "LdapHost", new[] { "ldap.example.com" }), "No LDAP server");

            Expect(t, "RADIUS without Message-Authenticator", With("Radius", 2, "Server", "r", "SharedSecret", "0123456789abcdef0"), "BlastRADIUS");
            t.Equal("hardened RADIUS is clean", "", string.Join(" | ", Check(With("Radius", 2, "Server", "r", "SharedSecret", "0123456789abcdef0", "MessageAuthenticator", "Require")).ToArray()));

            Expect(t, "plain HTTP", With("Http", 2, "Loginserver", "http://auth.corp.test/login"), "unencrypted");
            Expect(t, "modern TLS suggested", With("Http", 2, "Loginserver", "https://auth.corp.test/login"), "[Warning] TLS: HttpAuth");
            Expect(t, "unencrypted mail", With("MultiEmail", 2, "Servers", "[{\"Protocol\":1,\"UseSsl\":false,\"Server\":\"mail.corp.test\"}]"), "mail.corp.test is unencrypted");
            Expect(t, "sample plugin", With("Sample", 2), "[Error] Sample");
            Expect(t, "example scripts", With("Scripting", 2, "authe_sys", new[] { "True\tcmd.exe /c echo %USERNAME% %u %p %i %Ae %Ao %Gw authe>>%SystemDrive%\\sys.txt" }), "example scripts");
            Expect(t, "MySQL without encryption", With("MySql", 2, "Host", "db.corp.test"), "doesn't require encryption");
            Expect(t, "MySQL Logger zero dates", With("MySqlLogger", 16, "SessionMode", "True", "SessionTable", "s"), "zero date");

            i = With("Ssh", 2, "Host", "localhost");
            R.Call(i, "Set", Id("LocalMachine"), "ProtectExistingAccounts", "False");
            Expect(t, "account takeover", i, "takes over that account");

            i = With("Ssh", 2, "Host", "localhost");
            R.Get<List<Guid>>(i, "GatewayOrder").AddRange(new[] { Id("LocalMachine"), Id("Ldap") });
            Expect(t, "gateway order", i, "Move Local Machine");

            i = Input();
            R.Call(i, "Set", Guid.Empty, "OfflineLogon", "True");
            Expect(t, "offline logon without plugin", i, "[Error] Offline logon");

            i = With("MySql", 2, "UseModernConnector", "True");
            R.Set(i, "FrameworkRelease", 378389);
            Expect(t, "connector needs .NET 4.6.2", i, "4.6.2");
            Expect(t, "skipped revocation check", With("MySql", 2, "UseModernConnector", "True", "VerifyServerCertificate", "True", "SkipRevocationCheck", "True"), "revocation check");

            List<string> sorted = Check(With("Ldap", 2, "LdapHost", new[] { "ldap.example.com" }, "DoSearch", "True"));
            t.Check("errors come first", sorted[0].StartsWith("[Error]"), sorted[0]);
        }
    }
}
