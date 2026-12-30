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
using System.Reflection;
using System.Security.Authentication;
using System.Text;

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
        public const string PublicKeySetting = "AllowPublicKeyRetrieval";

        public static bool Modern = false;
        public static bool VerifyCertificate = false;
        public static bool AllowPublicKeyRetrieval = false;

        public static void Configure(Guid plugin)
        {
            OptionalSettings s = new OptionalSettings(plugin);
            Modern = s.GetBool(ModernSetting, false);
            VerifyCertificate = Modern && s.GetBool(VerifyCertificateSetting, false);
            AllowPublicKeyRetrieval = Modern && s.GetBool(PublicKeySetting, false);
        }

        public static OptionsEditor AddOptions(OptionsEditor editor)
        {
            return editor
                .Bool(ModernSetting, "Use the current MySQL connector (MySQL 8 and later, MariaDB)",
                    "Supports the default login method of MySQL 8 (caching_sha2_password) and TLS 1.2. Needs .NET Framework 4.6.2 or later.")
                .Bool(VerifyCertificateSetting, "Require TLS and verify the server certificate",
                    "The certificate must be trusted by Windows and match the host name.", false, ModernSetting)
                .Bool(PublicKeySetting, "Allow retrieval of the server's public key without TLS",
                    "Only needed for caching_sha2_password on servers without TLS. Less secure than TLS.", false, ModernSetting);
        }

        /// <summary>
        /// Uses the (unsaved) values of the editor, e.g. for the test button.
        /// </summary>
        public static void Configure(OptionsEditor editor)
        {
            Modern = editor.GetBool(ModernSetting);
            VerifyCertificate = Modern && editor.GetBool(VerifyCertificateSetting);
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
    }

    internal class MySqlException : DbException
    {
        private readonly int m_number;

        public MySqlException(string message, int number, Exception inner) : base(message, inner)
        {
            m_number = number;
        }

        public int Number { get { return m_number; } }

        // keeps the log output of the classic connector unchanged
        public override string ToString()
        {
            return InnerException is DbException ? InnerException.ToString() : base.ToString();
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
                    MySqlCompat.SetProperty(m_modern, "SslMode", "VerifyFull");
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

        public MySqlConnection(string connectionString)
        {
            IsModern = MySqlCompat.Modern;
            if (IsModern)
                Inner = (DbConnection)MySqlCompat.Create("MySqlConnection", connectionString);
            else
                Inner = MySqlCompat.Call<DbConnection>(() => new Legacy.MySqlConnection(connectionString));
        }

        public ConnectionState State { get { return Inner.State; } }
        public void Open() { MySqlCompat.Call(() => Inner.Open()); }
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
