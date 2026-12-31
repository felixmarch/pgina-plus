using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace pGina.RegressionTests
{
    /// <summary>
    /// Optional features of the plugins (pGina Plus 1.1.0).
    /// </summary>
    static class PluginFeatureTests
    {
        static byte[] B(string s) { return Encoding.UTF8.GetBytes(s); }

        // ------------------------------------------------------------------ availability

        public static void RunAvailability(TestRunner t)
        {
            Type marker = R.Shared("Types.IReportsServerAvailability");
            string[] expected = { "pGina.Plugin.Ldap.dll", "pGina.Plugin.MySQLAuth.dll", "pGina.Plugin.RADIUSPlugin.dll", "pGina.Plugin.SSHAuth.dll",
                "pGina.Plugin.HttpAuth.dll", "pGina.Plugin.Kerberos.dll", "pGina.Plugin.Email.dll", "pGina.Plugin.MultiEmail.dll" };
            foreach (string dll in expected)
                t.Check(dll + " supports offline logon", Program.LoadPlugin(dll).GetTypes().Any(x => x.IsClass && marker.IsAssignableFrom(x)), "marker missing");
            t.Check("Local Machine doesn't take part", !Program.LoadPlugin("pGina.Plugin.LocalMachine.dll").GetTypes().Any(x => x.IsClass && marker.IsAssignableFrom(x)), "marker present");

            Type http = R.Plugin("pGina.Plugin.HttpAuth.dll", "pGina.Plugin.HttpAuth.HttpAccessor");
            t.Check("HTTP connect failure is unavailable", R.Call<bool>(http, "IsUnavailable", WebExceptionStatus.ConnectFailure, 0), "");
            t.Check("HTTP 503 is unavailable", R.Call<bool>(http, "IsUnavailable", WebExceptionStatus.ProtocolError, 503), "");
            t.Check("HTTP 401 is a rejection", !R.Call<bool>(http, "IsUnavailable", WebExceptionStatus.ProtocolError, 401), "");
            t.Check("HTTP 500 is a rejection", !R.Call<bool>(http, "IsUnavailable", WebExceptionStatus.ProtocolError, 500), "");
            t.Check("certificate error is no outage", !R.Call<bool>(http, "IsUnavailable", WebExceptionStatus.TrustFailure, 0), "");

            Type ldap = R.Plugin("pGina.Plugin.Ldap.dll", "pGina.Plugin.Ldap.LdapExtensions");
            t.Check("LDAP 81 is unavailable", R.Call<bool>(ldap, "IsUnavailableCode", 81), "");
            t.Check("LDAP 49 is a rejection", !R.Call<bool>(ldap, "IsUnavailableCode", 49), "");
        }

        // ------------------------------------------------------------------ local machine, session limit

        public static void RunLocalMachine(TestRunner t)
        {
            Type ap = R.Plugin("pGina.Plugin.LocalMachine.dll", "pGina.Plugin.LocalMachine.AccountProtection");
            Func<bool> yes = () => true, no = () => false, never = () => { throw new Exception("password checked needlessly"); };
            Func<bool, bool, bool, bool, Func<bool>, string> d = (e, p, on, m, k) => R.Call(ap, "Decide", e, p, on, m, k).ToString();

            t.Equal("protection off", "Sync", d(true, false, false, false, never));
            t.Equal("new account", "Sync", d(false, false, true, false, never));
            t.Equal("managed account", "Sync", d(true, false, true, true, never));
            t.Equal("foreign account refused", "Deny", d(true, false, true, false, no));
            t.Equal("foreign account with its password", "LeaveUnchanged", d(true, false, true, false, yes));
            t.Equal("protected account refused", "Deny", d(true, true, false, true, no));
            t.Equal("protected account with its password", "LeaveUnchanged", d(true, true, false, false, yes));
            t.Equal("protected name isn't created", "Deny", d(false, true, false, false, never));

            string[] list = { "Administrator", "svc_*", @"PC\bob", "S-1-5-21-1-2-3-1500" };
            Func<string, string, bool> listed = (n, sid) => R.Call<bool>(ap, "IsListed", list, n, sid);
            t.Check("renamed built-in administrator", listed("Chef", "S-1-5-21-1-2-3-500"), "");
            t.Check("wildcard", listed("SVC_backup", "S-1-5-21-1-2-3-1001"), "");
            t.Check("domain prefix ignored", listed("Bob", null), "");
            t.Check("SID", listed("x", "S-1-5-21-1-2-3-1500"), "");
            t.Check("others not listed", !listed("bobby", "S-1-5-21-1-2-3-1002"), "");
            t.Equal("marker kept", "Staff (pGina created)", R.Call<string>(ap, "KeepMarker", "Staff"));

            string a = R.Call<string>(ap, "GenerateSecurePassword", 30), b = R.Call<string>(ap, "GenerateSecurePassword", 30);
            t.Check("secure password", a.Length == 30 && a != b && a.Any(char.IsUpper) && a.Any(char.IsLower) && a.Any(char.IsDigit) && a.Any(c => !char.IsLetterOrDigit(c)), a);
        }

        public static void RunSessionLimit(TestRunner t)
        {
            Type w = R.Plugin("pGina.Plugin.SessionLimit.dll", "pGina.Plugin.SessionLimit.LogoffWarning");
            int[] m = R.Call<int[]>(w, "ParseMinutes", "1, 10;5 5");
            t.Equal("minutes parsed", "10,5,1", string.Join(",", m.Select(x => x.ToString()).ToArray()));
            t.Check("invalid minutes", R.Call(w, "ParseMinutes", "5,x") == null && R.Call(w, "ParseMinutes", "0") == null, "");

            object o = R.New(w);
            Func<int, int, int> due = (session, seconds) =>
            {
                object[] a = { session, TimeSpan.FromSeconds(seconds), m, 0 };
                return R.Call<bool>(o, "IsDue", a) ? (int)a[3] : 0;
            };
            t.Equal("too early", 0, due(1, 900));
            t.Equal("first warning", 10, due(1, 610));
            t.Equal("only once", 0, due(1, 550));
            t.Equal("second warning", 5, due(1, 290));
            t.Equal("other session", 5, due(2, 290));
            t.Equal("last warning", 1, due(1, 50));
            t.Equal("no warning after the limit", 0, due(3, -5));
            R.Call(o, "Forget", 1);
            t.Equal("new session with the same id", 10, due(1, 600));
            t.Equal("message", "5 of 60\nbye", R.Call<string>(w, "Format", @"%m of %l\nbye", 5, 60));
        }

        // ------------------------------------------------------------------ RADIUS

        static byte[] Attr(byte type, byte[] v) { return new[] { type, (byte)(v.Length + 2) }.Concat(v).ToArray(); }

        static byte[] Packet(byte code, byte id, byte[] auth, params byte[][] attrs)
        {
            byte[] body = attrs.SelectMany(a => a).ToArray();
            int len = 20 + body.Length;
            return new[] { code, id, (byte)(len >> 8), (byte)len }.Concat(auth).Concat(body).ToArray();
        }

        static byte[] Hmac(byte[] d, string key) { using (var h = new HMACMD5(B(key))) return h.ComputeHash(d); }

        /// <summary>Builds a response independently of the plugin code. ma: 0 none, 1 valid, 2 wrong.</summary>
        static byte[] Response(byte[] req, string key, int ma)
        {
            byte[] reqAuth = req.Skip(4).Take(16).ToArray();
            byte[] filter = Attr(11, B("admins"));
            byte[] p = ma == 0 ? Packet(2, req[1], reqAuth, filter) : Packet(2, req[1], reqAuth, Attr(80, new byte[16]), filter);
            if (ma != 0) Buffer.BlockCopy(Hmac(p, ma == 1 ? key : "other"), 0, p, 22, 16);
            using (MD5 md5 = MD5.Create())
                Buffer.BlockCopy(md5.ComputeHash(p.Concat(B(key)).ToArray()), 0, p, 4, 16);
            return p;
        }

        const string Key = "testing-secret-123";

        /// <summary>Runs one authentication against a local server; returns "accept", "error" or "noresponse".</summary>
        static string RadiusCall(string mode, int ma, out byte[] request)
        {
            Type ct = R.Plugin("pGina.Plugin.RADIUSPlugin.dll", "pGina.Plugin.RADIUS.RADIUSClient");
            byte[] seen = null;
            using (UdpClient server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            {
                int port = ((IPEndPoint)server.Client.LocalEndPoint).Port;
                server.Client.ReceiveTimeout = 5000;
                Thread th = new Thread(() =>
                {
                    try
                    {
                        IPEndPoint ep = null;
                        seen = server.Receive(ref ep);
                        if (ma >= 0) { byte[] r = Response(seen, Key, ma); server.Send(r, r.Length, ep); }
                    }
                    catch { }
                });
                th.IsBackground = true;
                th.Start();
                object c = R.New(ct, new[] { "127.0.0.1" }, port, port, Key, "nas");
                R.Set(c, "timeout", ma >= 0 ? 5000 : 300);
                R.Set(c, "maxRetries", 0);
                R.Set(c, "messageAuthenticatorMode", mode);
                string result;
                try { result = R.Call<bool>(c, "Authenticate", "alice", "pw") ? "accept" : "reject"; }
                catch { result = R.Get<bool>(c, "noResponse") ? "noresponse" : "error"; }
                th.Join(2000);
                request = seen;
                return result;
            }
        }

        public static void RunRadius(TestRunner t)
        {
            Type ma = R.Plugin("pGina.Plugin.RADIUSPlugin.dll", "pGina.Plugin.RADIUS.MessageAuthenticator");
            t.Equal("default mode", "Off", R.Call<string>(ma, "NormalizeMode", (object)null));

            byte[] req;
            t.Equal("Off accepts", "accept", RadiusCall("Off", 0, out req));
            t.Equal("Off sends the unchanged request", (byte)1, req[20]);

            t.Equal("Require accepts a signed response", "accept", RadiusCall("Require", 1, out req));
            t.Check("request carries Message-Authenticator first", req[20] == 80 && req[21] == 18 && ((req[2] << 8) | req[3]) == req.Length, R.Hex(req));
            byte[] copy = (byte[])req.Clone();
            Array.Clear(copy, 22, 16);
            t.Equal("request signature", R.Hex(Hmac(copy, Key)), R.Hex(req.Skip(22).Take(16).ToArray()));

            t.Equal("Require rejects an unsigned response", "error", RadiusCall("Require", 0, out req));
            t.Equal("Require rejects a wrong signature", "error", RadiusCall("Require", 2, out req));
            t.Equal("Send accepts an unsigned response", "accept", RadiusCall("Send", 0, out req));
            t.Equal("Send rejects a wrong signature", "error", RadiusCall("Send", 2, out req));
            t.Equal("timeout is unavailable", "noresponse", RadiusCall("Off", -1, out req));

            byte[] auth = new byte[16];
            byte[] twice = Packet(2, 1, auth, Attr(80, new byte[16]), Attr(80, new byte[16]));
            t.Equal("duplicate attribute invalid", "Invalid", R.Call(ma, "Verify", twice, auth, Key).ToString());

            Type gm = R.Plugin("pGina.Plugin.RADIUSPlugin.dll", "pGina.Plugin.RADIUS.GroupMapping");
            byte[] vendor = new byte[] { 0, 0, 1, 0x37 }.Concat(Attr(16, B("vgroup"))).ToArray();
            byte[] resp = Packet(2, 1, auth, Attr(11, B("Admins")), Attr(6, new byte[] { 0, 0, 0, 6 }), Attr(81, new byte[] { 1 }.Concat(B("vlan7")).ToArray()), Attr(26, vendor));
            Func<string[], string> eval = rules => string.Join(",", R.Call<List<string>>(gm, "Evaluate", rules, resp, (Action<string>)(e => { })).ToArray());
            t.Equal("named attribute", "Administrators,Users", eval(new[] { "Filter-Id=admins -> Administrators, Users" }));
            t.Equal("wildcard and %v", "grp-Admins", eval(new[] { "filter_id=adm* -> grp-%v" }));
            t.Equal("integer attribute", "A", eval(new[] { "Service-Type=6 -> A" }));
            t.Equal("tunnel tag skipped", "vlan7", eval(new[] { "81=* -> %v" }));
            t.Equal("vendor attribute", "vgroup", eval(new[] { "vendor:311:16 -> x", "vendor:311:16=* -> %v" }));
            t.Equal("no match", "", eval(new[] { "Class=* -> A", "Filter-Id=admin -> B" }));
            t.Check("valid rules", R.Call(gm, "Validate", (object)new[] { "Class=a -> b" }) == null, "");
            t.Check("invalid rules", R.Call(gm, "Validate", (object)new[] { "nonsense" }) != null && R.Call(gm, "Validate", (object)new[] { "Foo=a -> b" }) != null, "");
        }

        // ------------------------------------------------------------------ LDAP

        public static void RunLdap(TestRunner t)
        {
            Type l = R.Plugin("pGina.Plugin.Ldap.dll", "pGina.Plugin.Ldap.LdapExtensions");
            t.Equal("filter escaping", @"(uid=\2a\29\28uid=\2a\5c)", R.Call<string>(l, "FillSearchFilter", "(uid=%u)", "*)(uid=*\\"));
            t.Equal("DN escaping", @"uid=a\,ou\=b,dc=x", R.Call<string>(l, "FillDnPattern", "uid=%u,dc=x", "a,ou=b"));
            t.Equal("DN edges", @"\#a\ ", R.Call<string>(l, "EscapeDnValue", "#a "));
            t.Equal("$ is literal", "(uid=a$1)", R.Call<string>(l, "FillSearchFilter", "(uid=%u)", "a$1"));
            t.Equal("plain bind names unchanged", @"CORP\bob", R.Call<string>(l, "FillDnPattern", @"CORP\%u", "bob"));
            t.Equal("nested filter", @"(member:1.2.840.113556.1.4.1941:=CN=a\5c,b,DC=x)", R.Call<string>(l, "NestedMemberFilter", @"CN=a\,b,DC=x"));
            t.Equal("domain of DN", "DC=corp,DC=test", R.Call<string>(l, "DomainOf", "CN=g,OU=o,DC=corp,DC=test"));
            t.Equal("bind name lookup", "(sAMAccountName=bob)", R.Call<string>(l, "BindNameFilter", @"CORP\bob"));

            t.Equal("RFC 3062 encoding", "300a" + "8103" + "6f6c64" + "8203" + "6e6577", R.Hex(R.Call<byte[]>(l, "EncodePasswordModify", null, "old", "new")));
            byte[] big = R.Call<byte[]>(l, "EncodePasswordModify", null, null, new string('x', 300));
            t.Equal("long BER lengths", "30820130" + "8282012c", R.Hex(big.Take(8).ToArray()));

            Func<string, string> ad = code => R.Call<string>(l, "DescribeAdError", "80090308: LdapErr: DSID-0C09042F, comment: AcceptSecurityContext error, data " + code + ", v4563");
            t.Check("locked account", ad("775").Contains("locked"), ad("775"));
            t.Check("expired password", ad("532").Contains("expired"), ad("532"));
            t.Check("disabled account", ad("533").Contains("disabled"), ad("533"));
            t.Check("wrong password keeps the default", ad("52e") == null, "");
        }

        // ------------------------------------------------------------------ MySQL

        const string MyAuth = "pGina.Plugin.MySQLAuth.dll", MyLog = "pGina.Plugin.MySqlLogger.dll", Ns = "pGina.Plugin.Common.MySql.";

        static string ConnString(string dll, int port, bool ssl)
        {
            object b = R.New(R.Plugin(dll, Ns + "MySqlConnectionStringBuilder"));
            R.Set(b, "Server", "127.0.0.1");
            R.Set(b, "Port", (uint)port);
            R.Set(b, "UserID", "pgina");
            R.Set(b, "Database", "db");
            R.Set(b, "Password", "p;w");
            if (ssl) R.Set(b, "SslMode", Enum.Parse(R.Plugin(dll, Ns + "MySqlSslMode"), "Required"));
            return R.Call<string>(b, "GetConnectionString", true);
        }

        static int ClosedPort()
        {
            TcpListener l = new TcpListener(IPAddress.Loopback, 0);
            l.Start();
            int p = ((IPEndPoint)l.LocalEndpoint).Port;
            l.Stop();
            return p;
        }

        static void CheckRefused(TestRunner t, string dll, string label)
        {
            Type compat = R.Plugin(dll, Ns + "MySqlCompat");
            object c = R.New(R.Plugin(dll, Ns + "MySqlConnection"), ConnString(dll, ClosedPort(), false));
            Exception e = R.Throws(() => R.Call(c, "Open"));
            t.Check(label + ": refused connection is unavailable", e != null && R.Call<bool>(compat, "IsUnavailable", e), e == null ? "connected" : e.ToString());
            if (e != null) t.Equal(label + ": error 1042", 1042, R.Get<int>(e, "Number"));
        }

        public static void RunMySql(TestRunner t)
        {
            Type compat = R.Plugin(MyAuth, Ns + "MySqlCompat");
            Type libs = R.Plugin(MyAuth, Ns + "OptionalLibraries");
            Type exType = R.Plugin(MyAuth, Ns + "MySqlException");
            t.Equal("classic connector by default", false, R.Get<bool>(compat, "Modern"));

            // the default path must produce exactly what the classic connector produces
            object legacy = R.New(Program.LoadPlugin("MySql.Data.dll").GetType("MySql.Data.MySqlClient.MySqlConnectionStringBuilder", true));
            R.Set(legacy, "Server", "127.0.0.1"); R.Set(legacy, "Port", 3306u); R.Set(legacy, "UserID", "pgina"); R.Set(legacy, "Database", "db"); R.Set(legacy, "Password", "p;w");
            t.Equal("classic connection string unchanged", R.Call<string>(legacy, "GetConnectionString", true), ConnString(MyAuth, 3306, false));
            object lc = R.New(R.Plugin(MyAuth, Ns + "MySqlConnection"), ConnString(MyAuth, 3306, false));
            t.Equal("classic connection used", "MySql.Data.MySqlClient.MySqlConnection", R.Get(lc, "Inner").GetType().FullName);
            object lcmd = R.New(R.Plugin(MyAuth, Ns + "MySqlCommand"), "INSERT INTO t VALUES (@m)", lc);
            object lp = R.Get(lcmd, "Parameters");
            R.Call(lp, "Add", "@m", Enum.Parse(R.Plugin(MyAuth, Ns + "MySqlDbType"), "Text"));
            var lparam = (System.Data.Common.DbParameter)lp.GetType().GetProperty("Item").GetValue(lp, new object[] { "@m" });
            lparam.Value = "x";
            t.Equal("classic parameter lookup", (object)"x", lparam.Value);
            CheckRefused(t, MyAuth, "classic");
            t.Check("access denied is no outage", !R.Call<bool>(compat, "IsUnavailable", R.New(exType, "Access denied", 1045, null)), "");
            t.Check("certificate error is no outage", !R.Call<bool>(compat, "IsUnavailable", R.New(exType, "x", 1042, new System.Security.Authentication.AuthenticationException("bad"))), "");
            t.Equal("classic: table name unchanged", "groups", R.Call<string>(lc, "QuoteTable", "groups"));
            Func<string, string> quote = n => R.Call<string>(compat, "QuoteTable", n, true);
            t.Equal("table name quoted", "`groups`", quote("groups"));
            t.Equal("qualified table name quoted", "`db`.`groups`", quote("db.groups"));
            foreach (string n in new[] { "`groups`", "groups g", "(SELECT 1) x", "a.b.c", "", "1abc" })
                t.Equal("other table text unchanged: " + n, n, quote(n));
            var unknown = System.Security.Cryptography.X509Certificates.X509ChainStatusFlags.RevocationStatusUnknown;
            t.Check("hint if only revocation is unknown", R.Call<bool>(compat, "OnlyRevocationUnknown", unknown | System.Security.Cryptography.X509Certificates.X509ChainStatusFlags.OfflineRevocation), "");
            t.Check("no hint for an untrusted certificate", !R.Call<bool>(compat, "OnlyRevocationUnknown", unknown | System.Security.Cryptography.X509Certificates.X509ChainStatusFlags.UntrustedRoot), "");
            t.Check("current connector not in the plugin folder", !File.Exists(Path.Combine(Program.PluginBins[0], "MySqlConnector.dll")), "found");

            // hashes that need no library
            Type h = R.Plugin(MyAuth, "pGina.Plugin.MySQLAuth.ModernHashes");
            Type alg = R.Plugin(MyAuth, "pGina.Plugin.MySQLAuth.PasswordHashAlgorithm");
            const string pw = "l\u00e8tmein";
            Func<string, string, string, bool> verify = (a, p, stored) =>
                R.Call<bool>(R.New(R.Plugin(MyAuth, "pGina.Plugin.MySQLAuth.UserEntry"), "u", Enum.Parse(alg, a), stored), "VerifyPassword", p);
            string[] pbkdf2 = {
                "pbkdf2_sha256$1000$seasalt12345$hqeOVop/e7T4hWq4Q3HMwJgz4D3qziqDI9xkqhK66B8=",
                "pbkdf2_sha1$1000$seasalt12345$yGQ6e6FWdaOPG0/vMid7bJH+Afo=",
                "$pbkdf2-sha256$1000$.//.AQIDBAUGBwgJCgsMDQ$3WMfmxzi1a/NG1fbz0HOXgpWRZowa00M1d5UdlJxUG4",
                "$pbkdf2-sha512$1000$.//.AQIDBAUGBwgJCgsMDQ$SIU2imQh91p01PrYJAbZ36oAon/Tuo9uNEzeu4zsprRrhTfQsVvKCG8qe7VRIStm8xLMqAch9j3Hw6xK4XHVVw",
                "{PBKDF2-SHA256}1000$.//.AQIDBAUGBwgJCgsMDQ$3WMfmxzi1a/NG1fbz0HOXgpWRZowa00M1d5UdlJxUG4",
                "pbkdf2_sha256$100$abc$JJQpa1+i/Wr29tLzxbbVhEhIp9WQfp5gWctD9jGU+IiHtNM4pBVaEQ==" };
            foreach (string v in pbkdf2)
                t.Check("PBKDF2 " + v.Substring(0, 22), verify("PBKDF2", pw, v) && !verify("PBKDF2", "wrong", v), "mismatch");
            foreach (string d in new[] { "SHA1", "SHA256", "SHA512" })
                t.Equal("PBKDF2 fallback " + d, R.Hex(R.Call<byte[]>(h, "Pbkdf2", d, B(pw), B("0123456789"), 50, 70)), R.Hex(R.Call<byte[]>(h, "Pbkdf2Managed", d, B(pw), B("0123456789"), 50, 70)));
            t.Check("malformed PBKDF2 refused", !verify("PBKDF2", pw, "garbage") && !verify("PBKDF2", pw, "pbkdf2_sha256$999999999$s$AAAA") && !verify("PBKDF2", pw, "pbkdf2_sha256$10$s$"), "");

            Type sql = R.Plugin(MyLog, "pGina.Plugin.MySqlLogger.SessionSql");
            t.Check("NULL for open sessions", R.Call<string>(sql, "InsertSession", "s").Contains("NOW(), NULL"), "");
            t.Check("open sessions found without zero literal", R.Call<string>(sql, "CloseUserSession", "s").Contains("logoutstamp IS NULL") && !R.Call<string>(sql, "CloseOpenSessions", "s").Contains("=0"), "");
            t.Equal("relaxed sql_mode", "ONLY_FULL_GROUP_BY,NO_ENGINE_SUBSTITUTION", R.Call<string>(sql, "RelaxedSqlMode", "ONLY_FULL_GROUP_BY,STRICT_TRANS_TABLES,NO_ZERO_IN_DATE,NO_ZERO_DATE,NO_ENGINE_SUBSTITUTION"));

            if (R.Call<int>(R.Shared("Settings.TlsPolicy"), "GetFrameworkRelease") < 394802)
            {
                t.Info("current connector skipped: needs .NET Framework 4.6.2");
                return;
            }
            t.Check("libraries found", R.Call(libs, "CheckAvailable") == null, (string)R.Call(libs, "CheckAvailable"));

            const string bc = "$2a$05$xS3sHFiqsuni1FEpJ7SJ6OMn4yuLaOv/3cG/LS/a8n775PcJY/nBi";
            foreach (string prefix in new[] { "$2a$", "$2b$", "$2y$" })
            {
                string v = prefix + bc.Substring(4);
                t.Check("bcrypt " + prefix, verify("BCRYPT", pw, v) && !verify("BCRYPT", "wrong", v), "mismatch");
            }
            t.Check("bcrypt reference vector", verify("BCRYPT", "U*U", "$2a$05$CCCCCCCCCCCCCCCCCCCCC.E5YPO9kmyuRGyh0XouQYb4YMJKvyOeW"), "mismatch");
            t.Check("malformed bcrypt refused", !verify("BCRYPT", pw, "nope") && !verify("BCRYPT", pw, "$2a$31$" + bc.Substring(7)), "");

            foreach (string dll in new[] { MyAuth, MyLog })
            {
                Type c = R.Plugin(dll, Ns + "MySqlCompat");
                R.Set(c, "Modern", true);
                try
                {
                    string label = dll == MyAuth ? "current" : "current (logger)";
                    t.Check(label + ": TLS required", ConnString(dll, 3306, true).IndexOf("Required", StringComparison.OrdinalIgnoreCase) >= 0, ConnString(dll, 3306, true));
                    R.Set(c, "VerifyCertificate", true);
                    t.Check(label + ": certificate verified", ConnString(dll, 3306, true).IndexOf("VerifyFull", StringComparison.OrdinalIgnoreCase) >= 0, "");
                    t.Check(label + ": revocation checked by default", ConnString(dll, 3306, true).IndexOf("Revocation", StringComparison.OrdinalIgnoreCase) < 0, "");
                    R.Set(c, "SkipRevocationCheck", true);
                    string skipped = ConnString(dll, 3306, true);
                    t.Check(label + ": revocation check skipped", skipped.Contains("Skip Certificate Revocation Check=True") && skipped.Contains("VerifyFull"), skipped);
                    R.Set(c, "VerifyCertificate", false);
                    t.Check(label + ": skipping needs verification", ConnString(dll, 3306, true).IndexOf("Revocation", StringComparison.OrdinalIgnoreCase) < 0, "");
                    R.Set(c, "SkipRevocationCheck", false);
                    if (dll == MyAuth) { CheckRefused(t, dll, label); CheckCertificateErrors(t, c); }
                    RunAgainstServer(t, dll, label);
                }
                finally { R.Set(c, "Modern", false); R.Set(c, "VerifyCertificate", false); R.Set(c, "SkipRevocationCheck", false); }
            }
        }

        static void CheckCertificateErrors(TestRunner t, Type compat)
        {
            Func<int, Exception> open = port => R.Throws(() => R.Call(R.New(R.Plugin(MyAuth, Ns + "MySqlConnection"), ConnString(MyAuth, port, false)), "Open"));
            using (FakeMySqlServer server = new FakeMySqlServer())
            {
                R.Set(compat, "VerifyCertificate", true);
                Exception e = open(server.Port);
                t.Check("missing TLS explained", e != null && R.Get<string>(e, "Details").Contains("does not support SSL"), e == null ? "connected" : e.ToString());

                server.Certificate = CoreFeatureTests.TestCertificate();
                if (server.Certificate == null) { t.Info("certificate check skipped on this runtime"); return; }
                foreach (bool skip in new[] { false, true })
                {
                    R.Set(compat, "SkipRevocationCheck", skip);
                    e = open(server.Port);
                    string label = skip ? "skipped revocation check" : "revocation check";
                    t.Check(label + ": untrusted certificate refused", e != null, "connected");
                    if (e == null) continue;
                    string details = R.Get<string>(e, "Details");
                    t.Check(label + ": reason given", details.StartsWith("The server certificate was rejected: ") && details.Contains("another host name") &&
                        !details.Contains("failed the revocation check"), details);
                    t.Check(label + ": no hint to skip revocation", !details.Contains("SkipRevocationCheck"), details);
                    t.Check(label + ": reason in the log", e.ToString().StartsWith(details), "");
                    t.Check(label + ": no outage", !R.Call<bool>(compat, "IsUnavailable", e), "");
                }
                R.Set(compat, "SkipRevocationCheck", false);
                R.Set(compat, "VerifyCertificate", false);
                object conn = R.New(R.Plugin(MyAuth, Ns + "MySqlConnection"), ConnString(MyAuth, server.Port, true));
                t.Check("TLS without verification accepts the certificate", R.Throws(() => R.Call(conn, "Open")) == null, "");
                R.Call(conn, "Close");
            }
        }

        static void RunAgainstServer(TestRunner t, string dll, string label)
        {
            using (FakeMySqlServer server = new FakeMySqlServer())
            {
                object conn = R.New(R.Plugin(dll, Ns + "MySqlConnection"), ConnString(dll, server.Port, false));
                R.Call(conn, "Open");
                Type cmdType = R.Plugin(dll, Ns + "MySqlCommand");

                object cmd = R.New(cmdType, "SELECT a, b FROM t WHERE a=@user", conn);
                R.Call(R.Get(cmd, "Parameters"), "AddWithValue", "@user", "o'neil");
                object rdr = R.Call(cmd, "ExecuteReader");
                t.Check(label + ": rows", R.Get<bool>(rdr, "HasRows") && R.Call<bool>(rdr, "Read"), "no rows");
                t.Equal(label + ": value", "value", rdr.GetType().GetProperty("Item").GetValue(rdr, new object[] { 1 }).ToString());
                t.Check(label + ": parameter escaped", server.Queries.Any(q => q.Contains("'o''neil'") || q.Contains(@"'o\'neil'")), string.Join(" | ", server.Queries.ToArray()));

                // the reader above is left open on purpose, as the plugin does
                cmd = R.New(cmdType, "INSERT INTO t VALUES (@ip, @m, @n)", conn);
                R.Call(cmd, "Prepare");
                object ps = R.Get(cmd, "Parameters");
                R.Call(ps, "AddWithValue", "ip", "10.0.0.1");
                R.Call(ps, "Add", "@m", Enum.Parse(R.Plugin(dll, Ns + "MySqlDbType"), "Text"));
                ((System.Data.Common.DbParameter)ps.GetType().GetProperty("Item").GetValue(ps, new object[] { "@m" })).Value = "hello";
                R.Call(ps, "AddWithValue", "@n", null);
                t.Equal(label + ": insert", 1, R.Call<int>(cmd, "ExecuteNonQuery"));
                t.Check(label + ": insert values", server.Queries.Any(q => q.Contains("'10.0.0.1'") && q.Contains("'hello'") && q.Contains("NULL")), string.Join(" | ", server.Queries.ToArray()));

                Exception e = R.Throws(() => R.Call(R.New(cmdType, "FAIL", conn), "ExecuteNonQuery"));
                t.Check(label + ": SQL error mapped", e != null && e.GetType().FullName == Ns + "MySqlException" && R.Get<int>(e, "Number") == 1146, e == null ? "no error" : e.ToString());
                R.Call(conn, "Close");
            }
        }
    }
}
