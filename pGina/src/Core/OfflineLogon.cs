using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Xml;
using System.Xml.Linq;

using log4net;
using Microsoft.Win32;

using pGina.Shared.Interfaces;
using pGina.Shared.Settings;
using pGina.Shared.Types;

namespace pGina.Core
{
    /// <summary>
    /// Cache of the optional offline logon (global settings "OfflineLogon" and
    /// "OfflineLogonDays").
    ///
    /// After a successful logon through a plugin that implements
    /// IReportsServerAvailability, a salted PBKDF2-SHA256 verifier of the password and
    /// the changes that such plugins made to the user information (groups, names,
    /// profile attributes) are stored.  Passwords are never stored.  The entries live in
    /// HKLM\SOFTWARE\pGina3\OfflineLogonCache, protected with DPAPI.
    /// </summary>
    public static class OfflineLogonCache
    {
        internal const string KeyName = "OfflineLogonCache";
        internal const int Iterations = 100000;
        private static readonly string KeyPath = pGinaDynamicSettings.pGinaRoot + @"\" + KeyName;
        private static readonly byte[] Entropy = Encoding.ASCII.GetBytes("pGina Plus offline logon cache");
        private static readonly ILog m_logger = LogManager.GetLogger("OfflineLogon");
        private static readonly object m_lock = new object();

        // replaced by tests
        internal static IOfflineStore Store = new RegistryStore();

        /// <summary>
        /// true if the offline logon is enabled.
        /// </summary>
        public static bool Enabled
        {
            get { return Settings.GetBool("OfflineLogon", false); }
        }

        internal static int Days
        {
            get { return Math.Max(1, Math.Min(3650, Settings.GetInt("OfflineLogonDays", 14))); }
        }

        /// <summary>
        /// Number of users with cached credentials.
        /// </summary>
        public static int Count
        {
            get
            {
                try { lock (m_lock) return Store.Names().Length; }
                catch { return 0; }
            }
        }

        /// <summary>
        /// Deletes all cached credentials.
        /// </summary>
        public static void Clear()
        {
            lock (m_lock)
                Store.Clear();
            m_logger.Info("All cached credentials for the offline logon were deleted.");
        }

        /// <summary>
        /// Deletes the cached credentials of a user, e.g. after a password change.
        /// Matches the entered user name and the final account name.  Never throws.
        /// </summary>
        public static void Forget(string username)
        {
            if (string.IsNullOrEmpty(username))
                return;
            try
            {
                lock (m_lock)
                {
                    foreach (string name in Store.Names())
                    {
                        OfflineEntry entry = LoadByName(name);
                        if (entry == null || name == NameOf(username) ||
                            string.Equals(entry.FinalUsername, username.Trim(), StringComparison.OrdinalIgnoreCase))
                        {
                            Store.Delete(name);
                            m_logger.InfoFormat("Cached credentials of {0} deleted.", username);
                        }
                    }
                }
            }
            catch (Exception e)
            {
                m_logger.ErrorFormat("Unable to delete cached credentials: {0}", e.Message);
            }
        }

        internal static string NameOf(string username)
        {
            using (SHA256 sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(username.Trim().ToUpperInvariant()))).Replace("-", "");
        }

        internal static OfflineEntry Load(string username)
        {
            lock (m_lock)
                return LoadByName(NameOf(username));
        }

        private static OfflineEntry LoadByName(string name)
        {
            byte[] data = Store.Read(name);
            if (data == null)
                return null;
            try
            {
                byte[] plain = ProtectedData.Unprotect(data, Entropy, DataProtectionScope.LocalMachine);
                return OfflineEntry.FromXml(Encoding.UTF8.GetString(plain));
            }
            catch (Exception e)
            {
                m_logger.WarnFormat("Ignoring an unreadable cache entry: {0}", e.Message);
                return null;
            }
        }

        internal static void Save(OfflineEntry entry)
        {
            byte[] data = ProtectedData.Protect(Encoding.UTF8.GetBytes(entry.ToXml()), Entropy, DataProtectionScope.LocalMachine);
            lock (m_lock)
            {
                Store.Write(NameOf(entry.Username), data);
                // drop expired entries of other users
                foreach (string name in Store.Names())
                {
                    OfflineEntry other = LoadByName(name);
                    if (other == null || other.IsExpired(DateTime.UtcNow, Days))
                        Store.Delete(name);
                }
            }
        }

        internal static void Delete(string username)
        {
            lock (m_lock)
                Store.Delete(NameOf(username));
        }

        private class RegistryStore : IOfflineStore
        {
            public string[] Names()
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(KeyPath))
                    return key == null ? new string[0] : key.GetValueNames();
            }

            public byte[] Read(string name)
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(KeyPath))
                    return key == null ? null : key.GetValue(name) as byte[];
            }

            public void Write(string name, byte[] data)
            {
                using (RegistryKey key = Registry.LocalMachine.CreateSubKey(KeyPath))
                    key.SetValue(name, data, RegistryValueKind.Binary);
            }

            public void Delete(string name)
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(KeyPath, true))
                    if (key != null) key.DeleteValue(name, false);
            }

            public void Clear()
            {
                Registry.LocalMachine.DeleteSubKeyTree(KeyPath, false);
            }
        }
    }

    internal interface IOfflineStore
    {
        string[] Names();
        byte[] Read(string name);
        void Write(string name, byte[] data);
        void Delete(string name);
        void Clear();
    }

    /// <summary>
    /// In-memory store, used by the regression tests.
    /// </summary>
    internal class MemoryOfflineStore : IOfflineStore
    {
        private readonly Dictionary<string, byte[]> m_data = new Dictionary<string, byte[]>();
        public string[] Names() { return m_data.Keys.ToArray(); }
        public byte[] Read(string name) { byte[] d; return m_data.TryGetValue(name, out d) ? d : null; }
        public void Write(string name, byte[] data) { m_data[name] = data; }
        public void Delete(string name) { m_data.Remove(name); }
        public void Clear() { m_data.Clear(); }
    }

    internal class OfflineEntry
    {
        public string Username;
        public string FinalUsername;
        public DateTime CreatedUtc;
        public int Iterations;
        public byte[] Salt;
        public byte[] Verifier;
        public List<Guid> Plugins = new List<Guid>();
        public List<OfflineStep> Steps = new List<OfflineStep>();

        public void SetPassword(string password, int iterations)
        {
            Iterations = iterations;
            Salt = Crypto.RandomBytes(16);
            Verifier = Crypto.Pbkdf2Sha256(Encoding.UTF8.GetBytes(password), Salt, Iterations, 32);
        }

        public bool CheckPassword(string password)
        {
            if (string.IsNullOrEmpty(password) || Salt == null || Verifier == null || Iterations < 1)
                return false;
            return Crypto.FixedTimeEquals(Verifier, Crypto.Pbkdf2Sha256(Encoding.UTF8.GetBytes(password), Salt, Iterations, 32));
        }

        public bool IsExpired(DateTime nowUtc, int days)
        {
            // an entry from the future means that the clock was set back
            if (CreatedUtc > nowUtc.AddMinutes(10))
                return true;
            return nowUtc - CreatedUtc > TimeSpan.FromDays(days);
        }

        public OfflineStep FindStep(string stage, Guid plugin)
        {
            return Steps.FirstOrDefault(s => s.Stage == stage && s.Plugin == plugin);
        }

        public string ToXml()
        {
            XElement root = new XElement("entry",
                new XAttribute("version", 1),
                new XAttribute("user", Username),
                new XAttribute("final", FinalUsername ?? ""),
                new XAttribute("created", CreatedUtc.Ticks.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("iterations", Iterations.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("salt", Convert.ToBase64String(Salt)),
                new XAttribute("verifier", Convert.ToBase64String(Verifier)));
            foreach (Guid p in Plugins)
                root.Add(new XElement("plugin", p.ToString()));
            foreach (OfflineStep s in Steps)
                root.Add(s.ToXml());
            return root.ToString(SaveOptions.DisableFormatting);
        }

        public static OfflineEntry FromXml(string xml)
        {
            XElement root = XElement.Parse(xml);
            OfflineEntry e = new OfflineEntry();
            e.Username = (string)root.Attribute("user");
            e.FinalUsername = (string)root.Attribute("final");
            e.CreatedUtc = new DateTime(long.Parse((string)root.Attribute("created"), CultureInfo.InvariantCulture), DateTimeKind.Utc);
            e.Iterations = int.Parse((string)root.Attribute("iterations"), CultureInfo.InvariantCulture);
            e.Salt = Convert.FromBase64String((string)root.Attribute("salt"));
            e.Verifier = Convert.FromBase64String((string)root.Attribute("verifier"));
            e.Plugins = root.Elements("plugin").Select(x => new Guid(x.Value)).ToList();
            e.Steps = root.Elements("step").Select(OfflineStep.FromXml).ToList();
            return e;
        }
    }

    /// <summary>
    /// The changes one plugin made to the user information in one stage.
    /// </summary>
    internal class OfflineStep
    {
        public const string Authentication = "auth";
        public const string Authorization = "authz";
        public const string Gateway = "gateway";

        // Properties that may be cached.  Passwords and the SID are left out on purpose.
        private static readonly PropertyInfo[] Cached = new string[] {
            "Username", "Domain", "Description", "Fullname", "Email", "LoginScript", "LocalProfilePath",
            "usri4_full_name", "usri4_max_storage", "usri4_profile", "usri4_home_dir_drive", "usri4_home_dir",
            "pgSMB_Filename", "pgSMB_SMBshare",
            "script_authe_sys", "script_autho_sys", "script_gateway_sys", "script_notification_sys",
            "script_notification_usr", "script_changepwd_sys", "script_changepwd_usr"
        }.Select(n => typeof(UserInformation).GetProperty(n)).ToArray();

        public string Stage;
        public Guid Plugin;
        public Dictionary<string, string> Properties = new Dictionary<string, string>();
        public List<GroupInformation> Added = new List<GroupInformation>();
        public List<string> Removed = new List<string>();

        internal class Snapshot
        {
            public Dictionary<string, string> Properties = new Dictionary<string, string>();
            public List<GroupInformation> Groups = new List<GroupInformation>();
        }

        public static Snapshot Take(UserInformation user)
        {
            Snapshot s = new Snapshot();
            foreach (PropertyInfo p in Cached)
            {
                object v = p.GetValue(user, null);
                s.Properties[p.Name] = v == null ? null : Convert.ToString(v, CultureInfo.InvariantCulture);
            }
            if (user.Groups != null)
                s.Groups.AddRange(user.Groups.Where(g => g != null).Select(Copy));
            return s;
        }

        public static OfflineStep Diff(string stage, Guid plugin, Snapshot before, UserInformation user)
        {
            Snapshot after = Take(user);
            OfflineStep step = new OfflineStep { Stage = stage, Plugin = plugin };
            foreach (KeyValuePair<string, string> kv in after.Properties)
                if (kv.Value != before.Properties[kv.Key])
                    step.Properties[kv.Key] = kv.Value;
            step.Added = after.Groups.Where(g => !before.Groups.Any(b => b.Name == g.Name)).ToList();
            step.Removed = before.Groups.Where(b => !after.Groups.Any(g => g.Name == b.Name)).Select(b => b.Name ?? "").ToList();
            return step;
        }

        public void Apply(UserInformation user)
        {
            foreach (KeyValuePair<string, string> kv in Properties)
            {
                PropertyInfo p = Cached.FirstOrDefault(c => c.Name == kv.Key);
                if (p != null)
                    p.SetValue(user, kv.Value == null ? null : Convert.ChangeType(kv.Value, p.PropertyType, CultureInfo.InvariantCulture), null);
            }
            if (user.Groups == null)
                user.Groups = new List<GroupInformation>();
            user.Groups.RemoveAll(g => g != null && Removed.Contains(g.Name ?? ""));
            foreach (GroupInformation g in Added)
                user.AddGroup(Copy(g));
        }

        private static GroupInformation Copy(GroupInformation g)
        {
            return new GroupInformation { Name = g.Name, Description = g.Description, SID = g.SID };
        }

        public XElement ToXml()
        {
            XElement x = new XElement("step", new XAttribute("stage", Stage), new XAttribute("plugin", Plugin.ToString()));
            foreach (KeyValuePair<string, string> kv in Properties)
            {
                XElement p = new XElement("prop", new XAttribute("name", kv.Key));
                if (kv.Value != null) p.Add(new XAttribute("value", kv.Value));
                x.Add(p);
            }
            foreach (GroupInformation g in Added)
            {
                XElement e = new XElement("add", new XAttribute("name", g.Name ?? ""));
                if (g.Description != null) e.Add(new XAttribute("description", g.Description));
                if (g.SID != null) e.Add(new XAttribute("sid", g.SID.Value));
                x.Add(e);
            }
            foreach (string r in Removed)
                x.Add(new XElement("remove", new XAttribute("name", r)));
            return x;
        }

        public static OfflineStep FromXml(XElement x)
        {
            OfflineStep s = new OfflineStep { Stage = (string)x.Attribute("stage"), Plugin = new Guid((string)x.Attribute("plugin")) };
            foreach (XElement p in x.Elements("prop"))
                s.Properties[(string)p.Attribute("name")] = (string)p.Attribute("value");
            foreach (XElement g in x.Elements("add"))
            {
                string sid = (string)g.Attribute("sid");
                s.Added.Add(new GroupInformation
                {
                    Name = (string)g.Attribute("name"),
                    Description = (string)g.Attribute("description"),
                    SID = sid == null ? null : new SecurityIdentifier(sid)
                });
            }
            s.Removed = x.Elements("remove").Select(r => (string)r.Attribute("name")).ToList();
            return s;
        }
    }

    /// <summary>
    /// Offline logon handling of one logon attempt.  Only created if the feature is enabled.
    /// </summary>
    internal class OfflineLogonSession
    {
        private static readonly ILog m_logger = LogManager.GetLogger("OfflineLogon");

        private readonly SessionProperties m_properties;
        private readonly string m_username;
        private readonly string m_password;
        private readonly List<Guid> m_accepted = new List<Guid>();
        private readonly List<Guid> m_rejected = new List<Guid>();
        private readonly List<Guid> m_unavailable = new List<Guid>();
        private readonly List<OfflineStep> m_steps = new List<OfflineStep>();
        private bool m_degraded = false;
        private bool m_denied = false;
        private bool m_passwordChanged = false;
        private OfflineEntry m_offline = null;

        internal static int Iterations = OfflineLogonCache.Iterations;

        private OfflineLogonSession(SessionProperties properties, string username, string password)
        {
            m_properties = properties;
            m_username = username;
            m_password = password;
        }

        /// <summary>
        /// Returns null if the offline logon is disabled or doesn't apply.
        /// </summary>
        public static OfflineLogonSession Begin(SessionProperties properties)
        {
            try
            {
                if (!OfflineLogonCache.Enabled)
                    return null;
                UserInformation user = properties.GetTrackedSingle<UserInformation>();
                if (string.IsNullOrEmpty(user.Username) || string.IsNullOrEmpty(user.Password))
                    return null;
                return new OfflineLogonSession(properties, user.Username, user.Password);
            }
            catch (Exception e)
            {
                m_logger.ErrorFormat("Offline logon not available: {0}", e.Message);
                return null;
            }
        }

        private UserInformation User
        {
            get { return m_properties.GetTrackedSingle<UserInformation>(); }
        }

        private static bool Supports(IPluginBase plugin)
        {
            return plugin is IReportsServerAvailability;
        }

        public BooleanResult Authenticate(IPluginAuthentication plugin)
        {
            if (!Supports(plugin))
                return plugin.AuthenticateUser(m_properties);

            OfflineStep.Snapshot before = OfflineStep.Take(User);
            string passwordBefore = User.Password;
            BooleanResult result;
            try
            {
                result = plugin.AuthenticateUser(m_properties);
            }
            catch
            {
                // an unexpected error is not a rejection
                if (ServerAvailability.IsUnavailable(m_properties, plugin.Uuid))
                    m_unavailable.Add(plugin.Uuid);
                throw;
            }

            if (result.Success)
            {
                m_accepted.Add(plugin.Uuid);
                CheckPasswordKept(passwordBefore);
                m_steps.Add(OfflineStep.Diff(OfflineStep.Authentication, plugin.Uuid, before, User));
            }
            else if (ServerAvailability.IsUnavailable(m_properties, plugin.Uuid))
                m_unavailable.Add(plugin.Uuid);
            else
                m_rejected.Add(plugin.Uuid);
            return result;
        }

        // Passwords are never cached, so a change of the password can't be replayed.
        private void CheckPasswordKept(string before)
        {
            if (User.Password != before)
            {
                m_passwordChanged = true;
                m_logger.WarnFormat("Credentials of {0} can't be cached: a plugin replaced the password.", m_username);
            }
        }

        /// <summary>
        /// Called after all authentication plugins ran.  Returns true if the cached
        /// credentials were accepted.  This also applies if only a plugin without a
        /// server (e.g. Local Machine) accepted the user, so that the cached groups are
        /// restored; in that case a failed check leaves the result unchanged.
        /// </summary>
        public bool TryOfflineAuthentication(ref BooleanResult result)
        {
            if (!result.Success)
                return TryOffline(ref result);
            if (m_accepted.Count > 0)
                return false;
            BooleanResult ignored = new BooleanResult();
            return TryOffline(ref ignored);
        }

        private bool TryOffline(ref BooleanResult result)
        {
            try
            {
                if (m_unavailable.Count == 0)
                    return false;

                OfflineEntry entry = OfflineLogonCache.Load(m_username);
                if (entry == null)
                {
                    m_logger.InfoFormat("Server unreachable and no cached credentials for {0}.", m_username);
                    return false;
                }
                if (entry.IsExpired(DateTime.UtcNow, OfflineLogonCache.Days))
                {
                    m_logger.InfoFormat("Cached credentials of {0} expired.", m_username);
                    OfflineLogonCache.Delete(m_username);
                    result.Message = "The authentication server can't be reached and the offline logon for this account has expired.";
                    return false;
                }
                // every plugin that accepted the user before must be unreachable now
                if (entry.Plugins.Count == 0 || !entry.Plugins.All(p => m_unavailable.Contains(p)))
                {
                    m_logger.InfoFormat("No offline logon for {0}: the plugin that accepted this user before is reachable or disabled.", m_username);
                    return false;
                }
                if (!entry.CheckPassword(m_password))
                {
                    m_logger.WarnFormat("Offline logon for {0} failed: wrong password.", m_username);
                    result.Message = "The authentication server can't be reached and the password doesn't match the cached credentials.";
                    return false;
                }

                PluginActivityInformation info = m_properties.GetTrackedSingle<PluginActivityInformation>();
                foreach (Guid p in entry.Plugins)
                {
                    OfflineStep step = entry.FindStep(OfflineStep.Authentication, p);
                    if (step != null)
                        step.Apply(User);
                    info.AddAuthenticateResult(p, new BooleanResult { Success = true, Message = "Offline logon with cached credentials" });
                }
                m_offline = entry;
                ServerAvailability.MarkOfflineLogon(m_properties);
                m_logger.InfoFormat("Offline logon for {0} with credentials cached on {1:u}.", m_username, entry.CreatedUtc);
                result = new BooleanResult { Success = true, Message = null };
                return true;
            }
            catch (Exception e)
            {
                m_logger.ErrorFormat("Offline logon failed: {0}", e);
                return false;
            }
        }

        public BooleanResult RunStep(string stage, IPluginBase plugin, Func<BooleanResult> run)
        {
            if (m_offline != null)
                return RunOfflineStep(stage, plugin, run);

            OfflineStep.Snapshot before = Supports(plugin) ? OfflineStep.Take(User) : null;
            string passwordBefore = User.Password;
            BooleanResult result;
            try
            {
                result = run();
            }
            catch
            {
                m_degraded = true;
                throw;
            }
            if (!result.Success)
                m_denied = true;
            if (before != null)
            {
                if (ServerAvailability.IsUnavailable(m_properties, plugin.Uuid))
                    m_degraded = true;
                CheckPasswordKept(passwordBefore);
                m_steps.Add(OfflineStep.Diff(stage, plugin.Uuid, before, User));
            }
            return result;
        }

        private BooleanResult RunOfflineStep(string stage, IPluginBase plugin, Func<BooleanResult> run)
        {
            if (!Supports(plugin))
                return run();

            OfflineStep step = m_offline.FindStep(stage, plugin.Uuid);
            if (ServerAvailability.IsUnavailable(m_properties, plugin.Uuid))
                return Replay(stage, plugin, step);

            OfflineStep.Snapshot before = OfflineStep.Take(User);
            try
            {
                BooleanResult result = run();
                if (!ServerAvailability.IsUnavailable(m_properties, plugin.Uuid))
                    return result;
            }
            catch
            {
                if (!ServerAvailability.IsUnavailable(m_properties, plugin.Uuid))
                    throw;
            }
            // undo what the plugin did before it lost its server
            OfflineStep.Diff(stage, plugin.Uuid, OfflineStep.Take(User), Restore(before)).Apply(User);
            return Replay(stage, plugin, step);
        }

        private static UserInformation Restore(OfflineStep.Snapshot s)
        {
            UserInformation u = new UserInformation();
            OfflineStep step = new OfflineStep { Properties = s.Properties, Added = s.Groups };
            step.Apply(u);
            return u;
        }

        private BooleanResult Replay(string stage, IPluginBase plugin, OfflineStep step)
        {
            if (step == null)
            {
                // the plugin was enabled after the last online logon
                if (stage == OfflineStep.Authorization)
                    return new BooleanResult { Success = false, Message = "Offline logon isn't possible because the configuration changed. Connect to the network and log on again." };
                return new BooleanResult { Success = true, Message = "Offline logon: no cached data" };
            }
            step.Apply(User);
            return new BooleanResult { Success = true, Message = "Offline logon: cached data used" };
        }

        /// <summary>
        /// Updates the cache after the logon chain finished.  Never throws.
        /// </summary>
        public void Complete(bool success)
        {
            if (m_offline != null)
                return;
            try
            {
                OfflineEntry existing = OfflineLogonCache.Load(m_username);

                if (m_passwordChanged)
                {
                    if (existing != null)
                        OfflineLogonCache.Delete(m_username);
                    return;
                }

                if (success && m_accepted.Count > 0)
                {
                    if (m_degraded)
                    {
                        // keep the complete entry instead of one with missing groups
                        m_logger.InfoFormat("Cache of {0} not updated: a server was unreachable during this logon.", m_username);
                        return;
                    }
                    OfflineEntry entry = new OfflineEntry();
                    entry.Username = m_username;
                    entry.FinalUsername = User.Username;
                    entry.CreatedUtc = DateTime.UtcNow;
                    entry.Plugins = m_accepted.ToList();
                    entry.Steps = m_steps;
                    if (existing != null && existing.Iterations == Iterations && existing.CheckPassword(m_password))
                    {
                        entry.Iterations = existing.Iterations;
                        entry.Salt = existing.Salt;
                        entry.Verifier = existing.Verifier;
                    }
                    else
                        entry.SetPassword(m_password, Iterations);
                    OfflineLogonCache.Save(entry);
                    m_logger.DebugFormat("Credentials of {0} cached for the offline logon.", m_username);
                    return;
                }

                if (existing == null)
                    return;

                if (!success && m_denied && !m_degraded && existing.Plugins.Any(p => m_accepted.Contains(p)))
                {
                    // authenticated, but no longer authorized
                    OfflineLogonCache.Delete(m_username);
                    m_logger.InfoFormat("Cached credentials of {0} deleted: access was denied.", m_username);
                }
                else if (existing.Plugins.Any(p => m_rejected.Contains(p)) && existing.CheckPassword(m_password))
                {
                    // the server rejects the cached password (changed password, disabled account)
                    OfflineLogonCache.Delete(m_username);
                    m_logger.InfoFormat("Cached credentials of {0} deleted: the server rejected them.", m_username);
                }
            }
            catch (Exception e)
            {
                m_logger.ErrorFormat("Unable to update the offline logon cache: {0}", e.Message);
            }
        }
    }
}
