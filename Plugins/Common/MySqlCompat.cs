// Shared by the MySQL plugins (linked into each project as Common\MySqlCompat.cs).
//
// Thin wrappers with the same names as the classes of MySql.Data.MySqlClient.  By
// default every call goes unchanged to the classic connector (MySql.Data 6.4.3).
// With the optional setting "UseModernConnector" the current MySqlConnector is
// loaded at runtime from <install dir>\lib\mysql, so the plugins still build for
// and run on .NET Framework 4.0.
using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.IO;
using System.Net.Security;
using System.Reflection;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;

using Legacy = MySql.Data.MySqlClient;

namespace pGina.Plugin.Common.MySql
{
    /// <summary>
    /// Loads the optional libraries from <install dir>\lib\mysql.
    /// </summary>
    internal static class OptionalLibraries
    {
        // set by the regression tests
        internal static string DirectoryOverride = null;

        private static readonly object m_lock = new object();
        private static readonly Dictionary<string, Assembly> m_loaded = new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase);
        private static string m_dir = null;

        public static string FindDirectory()
        {
            if (DirectoryOverride != null)
                return DirectoryOverride;

            string plugin = Path.GetDirectoryName(typeof(OptionalLibraries).Assembly.Location);
            List<string> candidates = new List<string>();
            candidates.Add(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"lib\mysql"));
            if (!string.IsNullOrEmpty(plugin))
            {
                candidates.Add(Path.Combine(plugin, @"..\..\lib\mysql"));          // <install dir>\Plugins\Core
                candidates.Add(Path.Combine(plugin, @"..\..\lib\mysql-modern"));   // build tree: Plugins\Core\bin
            }
            foreach (string c in candidates)
                if (File.Exists(Path.Combine(c, "MySqlConnector.dll")))
                    return Path.GetFullPath(c);
            return null;
        }

        /// <summary>
        /// Returns null if the libraries can be used, otherwise the reason.
        /// </summary>
        public static string CheckAvailable()
        {
            if (pGina.Shared.Settings.TlsPolicy.GetFrameworkRelease() < 394802)
                return "This option needs .NET Framework 4.6.2 or later.";
            if (FindDirectory() == null)
                return @"The optional MySQL libraries were not found in the folder lib\mysql of the pGina installation.";
            return null;
        }

        public static Assembly Load(string name)
        {
            lock (m_lock)
            {
                Assembly a;
                if (m_loaded.TryGetValue(name, out a))
                    return a;

                string problem = CheckAvailable();
                if (problem != null)
                    throw new InvalidOperationException(problem);

                if (m_dir == null)
                {
                    m_dir = FindDirectory();
                    AppDomain.CurrentDomain.AssemblyResolve += Resolve;
                }
                a = Assembly.LoadFrom(Path.Combine(m_dir, name + ".dll"));
                m_loaded[name] = a;
                return a;
            }
        }

        // Replaces the binding redirects that a .NET 4.0 host doesn't have.
        private static Assembly Resolve(object sender, ResolveEventArgs args)
        {
            try
            {
                AssemblyName wanted = new AssemblyName(args.Name);
                if (wanted.Name.EndsWith(".resources", StringComparison.OrdinalIgnoreCase) ||
                    wanted.Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    return null;
                string file = Path.Combine(m_dir, wanted.Name + ".dll");
                if (!File.Exists(file))
                    return null;
                AssemblyName have = AssemblyName.GetAssemblyName(file);
                if (BitConverter.ToString(have.GetPublicKeyToken() ?? new byte[0]) != BitConverter.ToString(wanted.GetPublicKeyToken() ?? new byte[0]))
                    return null;
                return Assembly.LoadFrom(file);
            }
            catch
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Chooses the connector for the connections created next.
    /// </summary>
    internal static class MySqlCompat
    {
        public const string ModernSetting = "UseModernConnector";
        public const string VerifyCertificateSetting = "VerifyServerCertificate";
        public const string SkipRevocationSetting = "SkipRevocationCheck";
        public const string PublicKeySetting = "AllowPublicKeyRetrieval";

        public static bool Modern = false;
        public static bool VerifyCertificate = false;
        public static bool SkipRevocationCheck = false;
        public static bool AllowPublicKeyRetrieval = false;

        public static void Configure(Guid plugin)
        {
            OptionalSettings s = new OptionalSettings(plugin);
            Modern = s.GetBool(ModernSetting, false);
            VerifyCertificate = Modern && s.GetBool(VerifyCertificateSetting, false);
            SkipRevocationCheck = VerifyCertificate && s.GetBool(SkipRevocationSetting, false);
            AllowPublicKeyRetrieval = Modern && s.GetBool(PublicKeySetting, false);
        }

        public static OptionsEditor AddOptions(OptionsEditor editor)
        {
            return editor
                .Bool(ModernSetting, "Use the current MySQL connector (MySQL 8 and later, MariaDB)",
                    "Supports the default login method of MySQL 8 (caching_sha2_password) and TLS 1.2. Needs .NET Framework 4.6.2 or later.")
                .Bool(VerifyCertificateSetting, "Require TLS and verify the server certificate",
                    "The certificate must be trusted by Windows, match the host name and must not be revoked.", false, ModernSetting)
                .Bool(SkipRevocationSetting, "Don't check whether the certificate was revoked",
                    "For private CAs whose certificates have no reachable CRL or OCSP address. Trust and host name are still checked, but revoked certificates are accepted.", false, VerifyCertificateSetting)
                .Bool(PublicKeySetting, "Allow retrieval of the server's public key without TLS",
                    "Only needed for caching_sha2_password on servers without TLS. Less secure than TLS.", false, ModernSetting)
                .DisableWhile(PublicKeySetting, VerifyCertificateSetting);
        }

        /// <summary>
        /// Uses the (unsaved) values of the editor, e.g. for the test button.
        /// </summary>
        public static void Configure(OptionsEditor editor)
        {
            Modern = editor.GetBool(ModernSetting);
            VerifyCertificate = Modern && editor.GetBool(VerifyCertificateSetting);
            SkipRevocationCheck = VerifyCertificate && editor.GetBool(SkipRevocationSetting);
            AllowPublicKeyRetrieval = Modern && editor.GetBool(PublicKeySetting);
        }

        internal static Assembly ModernAssembly()
        {
            try
            {
                return OptionalLibraries.Load("MySqlConnector");
            }
            catch (Exception e)
            {
                throw new MySqlException("Unable to load the current MySQL connector: " + e.Message, 0, e);
            }
        }

        internal static object Create(string type, params object[] args)
        {
            try
            {
                return Activator.CreateInstance(ModernAssembly().GetType("MySqlConnector." + type, true), args);
            }
            catch (TargetInvocationException e)
            {
                throw Translate(e.InnerException);
            }
        }

        internal static void SetProperty(object target, string name, object value)
        {
            try
            {
                PropertyInfo p = target.GetType().GetProperty(name);
                if (p.PropertyType.IsEnum)
                    value = Enum.Parse(p.PropertyType, (string)value);
                p.SetValue(target, value, null);
            }
            catch (TargetInvocationException e)
            {
                throw Translate(e.InnerException);
            }
        }

        internal static Exception Translate(Exception e)
        {
            Legacy.MySqlException legacy = e as Legacy.MySqlException;
            if (legacy != null)
                return new MySqlException(legacy.Message, legacy.Number, legacy);

            if (e is DbException && e.GetType().FullName == "MySqlConnector.MySqlException")
                return new MySqlException(e.Message, (int)e.GetType().GetProperty("Number").GetValue(e, null), e);
            return e;
        }

        internal static T Call<T>(Func<T> f)
        {
            try
            {
                return f();
            }
            catch (DbException e)
            {
                Exception t = Translate(e);
                if (t == e) throw;
                throw t;
            }
        }

        internal static void Call(Action a)
        {
            Call<object>(delegate { a(); return null; });
        }

        /// <summary>
        /// true if the error means that the database server could not be reached.
        /// Rejected logins, certificate problems and SQL errors don't count.
        /// </summary>
        public static bool IsUnavailable(Exception e)
        {
            MySqlException m = e as MySqlException;
            if (m == null)
                return false;
            for (Exception inner = m.InnerException; inner != null; inner = inner.InnerException)
            {
                if (inner is AuthenticationException)
                    return false;
                string text = inner.Message ?? "";
                if (text.IndexOf("SSL", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    text.IndexOf("TLS", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    text.IndexOf("certificate", StringComparison.OrdinalIgnoreCase) >= 0)
                    return false;
            }
            switch (m.Number)
            {
                case 1040:  // too many connections
                case 1042:  // unable to connect
                case 1053:  // server shutdown in progress
                case 2002:
                case 2003:
                case 2006:  // server has gone away
                case 2013:  // lost connection
                    return true;
            }
            return false;
        }

        private static readonly Regex PlainName = new Regex(@"^[A-Za-z_\u0080-\uFFFF][A-Za-z0-9_$\u0080-\uFFFF]*(\.[A-Za-z_\u0080-\uFFFF][A-Za-z0-9_$\u0080-\uFFFF]*)?\z");

        /// <summary>
        /// Quotes a plain table name ("groups", "db.groups") for the current connector,
        /// because MySQL 8 made "groups", the default group table, a reserved word.
        /// Other text, e.g. an already quoted name or an alias, is left as it is.
        /// </summary>
        public static string QuoteTable(string name, bool modern)
        {
            if (!modern || name == null || !PlainName.IsMatch(name))
                return name;
            return "`" + name.Replace(".", "`.`") + "`";
        }

        private const string RejectedPrefix = "The remote certificate was rejected due to the following error: ";
        private const string RevocationHint = "If a private CA issued it and offers no revocation information, enable the option \"Don't check whether the certificate was revoked\" (" + SkipRevocationSetting + ").";

        /// <summary>
        /// Explains why the current connector couldn't open a connection.  It reports
        /// certificate problems as "unable to connect" (1042) with a short message.
        /// Returns null if there is nothing to add.
        /// </summary>
        internal static string Explain(MySqlException e, string connectionString)
        {
            if (e.Number != 1042)
                return null;
            for (Exception inner = e.InnerException; inner != null; inner = inner.InnerException)
            {
                string text = inner.Message ?? "";
                if (inner is AuthenticationException && text.StartsWith(RejectedPrefix, StringComparison.Ordinal))
                    return ExplainRejection(text.Substring(RejectedPrefix.Length), connectionString);
            }

            List<string> parts = new List<string>();
            for (Exception x = e; x != null; x = x.InnerException)
            {
                string text = (x.Message ?? "").Trim();
                if (text.Length > 0 && !parts.Contains(text))
                    parts.Add(text);
            }
            return string.Join(": ", parts.ToArray());
        }

        private static string ExplainRejection(string errors, string connectionString)
        {
            List<string> reasons = new List<string>();
            string hint = null;
            if (errors.Contains("RemoteCertificateNotAvailable"))
                reasons.Add("the server sent no certificate");
            if (errors.Contains("RemoteCertificateNameMismatch"))
                reasons.Add("it was issued for another host name");
            if (errors.Contains("RemoteCertificateChainErrors"))
            {
                X509ChainStatusFlags status = X509ChainStatusFlags.NoError;
                bool revocationChecked = true;
                string found = null;
                try
                {
                    DbConnectionStringBuilder b = (DbConnectionStringBuilder)Create("MySqlConnectionStringBuilder", connectionString);
                    revocationChecked = !(bool)GetProperty(b, "SkipCertificateRevocationCheck");
                    found = ProbeChain(b, revocationChecked, out status);
                }
                catch (Exception) { }

                if (found != null)
                {
                    reasons.Add(found);
                    if (OnlyRevocationUnknown(status))
                        hint = RevocationHint;
                }
                else
                {
                    reasons.Add("it isn't trusted, has expired or failed the revocation check");
                    if (revocationChecked)
                        hint = RevocationHint;
                }
            }
            if (reasons.Count == 0)
                reasons.Add(errors);
            return "The server certificate was rejected: " + string.Join("; ", reasons.ToArray()).TrimEnd('.') + "." + (hint == null ? "" : " " + hint);
        }

        private static object GetProperty(object target, string name)
        {
            return target.GetType().GetProperty(name).GetValue(target, null);
        }

        private const X509ChainStatusFlags RevocationUnknown = X509ChainStatusFlags.RevocationStatusUnknown | X509ChainStatusFlags.OfflineRevocation;

        internal static bool OnlyRevocationUnknown(X509ChainStatusFlags status)
        {
            return status != X509ChainStatusFlags.NoError && (status & ~RevocationUnknown) == 0;
        }

        private static readonly object m_probeLock = new object();
        private static string m_probeKey, m_probeResult;
        private static X509ChainStatusFlags m_probeStatus;
        private static DateTime m_probeTime;

        // The connector doesn't tell what is wrong with the chain.  Look at the
        // certificate in a second handshake, which is aborted before any login data
        // is sent.  The result is only used for the explanation.
        private static string ProbeChain(DbConnectionStringBuilder original, bool checkRevocation, out X509ChainStatusFlags status)
        {
            string server = (string)GetProperty(original, "Server");
            uint port = (uint)GetProperty(original, "Port");
            string key = server + ":" + port + ":" + checkRevocation;
            lock (m_probeLock)
            {
                if (key == m_probeKey && DateTime.UtcNow - m_probeTime < TimeSpan.FromSeconds(30))
                {
                    status = m_probeStatus;
                    return m_probeResult;
                }
            }

            DbConnectionStringBuilder b = (DbConnectionStringBuilder)Create("MySqlConnectionStringBuilder");
            SetProperty(b, "Server", server);
            SetProperty(b, "Port", port);
            SetProperty(b, "UserID", GetProperty(original, "UserID"));
            SetProperty(b, "SslMode", "Required");
            SetProperty(b, "Pooling", false);
            SetProperty(b, "ConnectionTimeout", 5u);

            X509ChainStatusFlags flags = X509ChainStatusFlags.NoError;
            string result = null;
            RemoteCertificateValidationCallback look = delegate(object sender, X509Certificate cert, X509Chain presented, SslPolicyErrors errors)
            {
                try
                {
                    if (cert != null)
                    {
                        X509Chain chain = new X509Chain();
                        chain.ChainPolicy.RevocationMode = checkRevocation ? X509RevocationMode.Online : X509RevocationMode.NoCheck;
                        chain.ChainPolicy.RevocationFlag = X509RevocationFlag.ExcludeRoot;
                        chain.ChainPolicy.UrlRetrievalTimeout = TimeSpan.FromSeconds(5);
                        chain.ChainPolicy.ApplicationPolicy.Add(new System.Security.Cryptography.Oid("1.3.6.1.5.5.7.3.1"));  // server authentication
                        if (presented != null)
                        {
                            chain.ChainPolicy.ExtraStore.AddRange(presented.ChainPolicy.ExtraStore);
                            foreach (X509ChainElement element in presented.ChainElements)
                                chain.ChainPolicy.ExtraStore.Add(element.Certificate);
                        }
                        chain.Build(new X509Certificate2(cert));
                        List<string> texts = new List<string>();
                        foreach (X509ChainStatus s in chain.ChainStatus)
                        {
                            flags |= s.Status;
                            string text = (s.StatusInformation ?? "").Trim().TrimEnd('.');
                            if (text.Length == 0) text = s.Status.ToString();
                            if (!texts.Contains(text)) texts.Add(text);
                        }
                        if (texts.Count > 0)
                            result = string.Join("; ", texts.ToArray());
                        chain.Reset();
                    }
                }
                catch (Exception) { }
                return false;
            };
            try
            {
                using (DbConnection c = (DbConnection)Create("MySqlConnection", b.ConnectionString))
                {
                    SetProperty(c, "RemoteCertificateValidationCallback", look);
                    c.Open();
                }
            }
            catch (Exception) { }  // expected, the callback rejects the certificate

            lock (m_probeLock)
            {
                m_probeKey = key;
                m_probeResult = result;
                m_probeStatus = flags;
                m_probeTime = DateTime.UtcNow;
            }
            status = flags;
            return result;
        }
    }

    internal class MySqlException : DbException
    {
        private readonly int m_number;
        internal string Explanation;

        public MySqlException(string message, int number, Exception inner) : base(message, inner)
        {
            m_number = number;
        }

        public int Number { get { return m_number; } }

        /// <summary>
        /// The message for the log and for administrators.  Message itself stays as
        /// the connector wrote it, because it may be shown to users.
        /// </summary>
        public string Details { get { return Explanation ?? Message; } }

        // keeps the log output of the classic connector unchanged
        public override string ToString()
        {
            string text = InnerException is DbException ? InnerException.ToString() : base.ToString();
            return Explanation == null ? text : Explanation + Environment.NewLine + text;
        }
    }

    internal enum MySqlSslMode { Required }
    internal enum MySqlDbType { Text }

    internal class MySqlConnectionStringBuilder
    {
        private readonly Legacy.MySqlConnectionStringBuilder m_legacy;
        private readonly DbConnectionStringBuilder m_modern;

        public MySqlConnectionStringBuilder()
        {
            if (MySqlCompat.Modern)
            {
                m_modern = (DbConnectionStringBuilder)MySqlCompat.Create("MySqlConnectionStringBuilder");
                // keep CHAR(36) columns as text, the callers only read text
                MySqlCompat.SetProperty(m_modern, "GuidFormat", "None");
                if (MySqlCompat.VerifyCertificate)
                {
                    MySqlCompat.SetProperty(m_modern, "SslMode", "VerifyFull");
                    // the connector refuses this setting in every other mode
                    if (MySqlCompat.SkipRevocationCheck)
                        MySqlCompat.SetProperty(m_modern, "SkipCertificateRevocationCheck", true);
                }
                if (MySqlCompat.AllowPublicKeyRetrieval)
                    MySqlCompat.SetProperty(m_modern, "AllowPublicKeyRetrieval", true);
            }
            else
                m_legacy = new Legacy.MySqlConnectionStringBuilder();
        }

        private void Set(string name, string value)
        {
            MySqlCompat.SetProperty(m_modern, name, value ?? "");
        }

        public string Server { set { if (m_legacy != null) m_legacy.Server = value; else Set("Server", value); } }
        public uint Port { set { if (m_legacy != null) m_legacy.Port = value; else MySqlCompat.SetProperty(m_modern, "Port", value); } }
        public string UserID { set { if (m_legacy != null) m_legacy.UserID = value; else Set("UserID", value); } }
        public string Database { set { if (m_legacy != null) m_legacy.Database = value; else Set("Database", value); } }
        public string Password { set { if (m_legacy != null) m_legacy.Password = value; else Set("Password", value); } }

        public MySqlSslMode SslMode
        {
            set
            {
                if (m_legacy != null) m_legacy.SslMode = Legacy.MySqlSslMode.Required;
                else if (!MySqlCompat.VerifyCertificate) MySqlCompat.SetProperty(m_modern, "SslMode", "Required");
            }
        }

        public string GetConnectionString(bool includePass)
        {
            if (m_legacy != null)
                return m_legacy.GetConnectionString(includePass);
            return m_modern.ConnectionString;
        }
    }

    internal class MySqlConnection : IDisposable
    {
        internal readonly DbConnection Inner;
        internal readonly bool IsModern;
        internal DbDataReader OpenReader;
        private readonly string m_connectionString;

        public MySqlConnection(string connectionString)
        {
            IsModern = MySqlCompat.Modern;
            m_connectionString = connectionString;
            if (IsModern)
                Inner = (DbConnection)MySqlCompat.Create("MySqlConnection", connectionString);
            else
                Inner = MySqlCompat.Call<DbConnection>(() => new Legacy.MySqlConnection(connectionString));
        }

        public ConnectionState State { get { return Inner.State; } }
        public void Open()
        {
            try
            {
                MySqlCompat.Call(() => Inner.Open());
            }
            catch (MySqlException e)
            {
                if (IsModern)
                    e.Explanation = MySqlCompat.Explain(e, m_connectionString);
                throw;
            }
        }

        public string QuoteTable(string name) { return MySqlCompat.QuoteTable(name, IsModern); }
        public void Close() { CloseReader(); MySqlCompat.Call(() => Inner.Close()); }
        public void Dispose() { CloseReader(); MySqlCompat.Call(() => Inner.Dispose()); }

        // The plugin code sometimes leaves a reader open, which only the classic connector tolerates.
        internal void CloseReader()
        {
            if (OpenReader != null)
            {
                DbDataReader r = OpenReader;
                OpenReader = null;
                if (!r.IsClosed)
                    MySqlCompat.Call(() => r.Close());
            }
        }
    }

    internal class MySqlCommand : IDisposable
    {
        private readonly MySqlConnection m_conn;
        private readonly DbCommand m_cmd;
        private readonly MySqlParameterCollection m_params;

        public MySqlCommand(string sql, MySqlConnection conn)
        {
            m_conn = conn;
            if (conn != null && conn.IsModern)
            {
                m_cmd = MySqlCompat.Call<DbCommand>(() => conn.Inner.CreateCommand());
                m_cmd.CommandText = sql;
            }
            else
                m_cmd = new Legacy.MySqlCommand(sql, conn == null ? null : (Legacy.MySqlConnection)conn.Inner);
            m_params = new MySqlParameterCollection(m_cmd);
        }

        public MySqlParameterCollection Parameters { get { return m_params; } }

        public void Prepare()
        {
            // The parameters are added after this call; the current connector sends the
            // values safely without a prepared statement.
            if (m_cmd is Legacy.MySqlCommand)
                MySqlCompat.Call(() => m_cmd.Prepare());
        }

        public int ExecuteNonQuery()
        {
            if (m_conn != null) m_conn.CloseReader();
            return MySqlCompat.Call(() => m_cmd.ExecuteNonQuery());
        }

        public MySqlDataReader ExecuteReader()
        {
            if (m_conn != null) m_conn.CloseReader();
            DbDataReader r = MySqlCompat.Call(() => m_cmd.ExecuteReader());
            if (m_conn != null && m_conn.IsModern)
                m_conn.OpenReader = r;
            return new MySqlDataReader(r, m_conn != null && m_conn.IsModern);
        }

        public void Dispose() { MySqlCompat.Call(() => m_cmd.Dispose()); }
    }

    internal class MySqlParameterCollection
    {
        private readonly DbCommand m_cmd;
        public MySqlParameterCollection(DbCommand cmd) { m_cmd = cmd; }

        public void AddWithValue(string name, object value)
        {
            Legacy.MySqlCommand legacy = m_cmd as Legacy.MySqlCommand;
            if (legacy != null)
            {
                legacy.Parameters.AddWithValue(name, value);
                return;
            }
            DbParameter p = m_cmd.CreateParameter();
            p.ParameterName = name.StartsWith("@") ? name : "@" + name;
            p.Value = value ?? DBNull.Value;
            m_cmd.Parameters.Add(p);
        }

        public void Add(string name, MySqlDbType type)
        {
            Legacy.MySqlCommand legacy = m_cmd as Legacy.MySqlCommand;
            if (legacy != null)
                legacy.Parameters.Add(name, Legacy.MySqlDbType.Text);
            else
                AddWithValue(name, null);
        }

        public DbParameter this[string name] { get { return m_cmd.Parameters[name]; } }
    }

    internal class MySqlDataReader
    {
        private readonly DbDataReader m_reader;
        private readonly bool m_modern;

        public MySqlDataReader(DbDataReader reader, bool modern)
        {
            m_reader = reader;
            m_modern = modern;
        }

        public bool HasRows { get { return MySqlCompat.Call(() => m_reader.HasRows); } }
        public bool Read() { return MySqlCompat.Call(() => m_reader.Read()); }
        public void Close() { MySqlCompat.Call(() => m_reader.Close()); }

        public object this[int i]
        {
            get
            {
                object v = MySqlCompat.Call(() => m_reader[i]);
                // binary columns: the callers expect text
                if (m_modern && v is byte[])
                    return Encoding.UTF8.GetString((byte[])v);
                return v;
            }
        }
    }
}
