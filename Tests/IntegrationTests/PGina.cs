using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using System.Xml.Linq;
using Microsoft.Win32;

namespace pGina.IntegrationTests
{
    static class Plugin
    {
        public const string LocalMachine = "12fa152d-a2e3-4c8d-9535-5dcd49dfcb6d";
        public const string HttpAuth = "c4ff794f-5843-4bef-90ba-b5e4e488c662";
        public const string SingleUser = "81f8034e-e278-4754-b10c-7066656de5b7";
        public const string Sample = "16fc47c0-f17b-4d99-a820-edbf0b0c764a";
        public const string SessionLimit = "d73131d7-7af2-47bb-bbf4-4f8583b44962";
        public const string Radius = "350047a0-2d0b-4e24-9f99-16cd18d6b142";
        public const string Ldap = "0f52390b-c781-43ae-bd62-553c77fa4cf7";
        public const string MySql = "a89df410-53ca-4fe1-a6ca-4479b841ca19";
        public const string MySqlLogger = "b68cf064-9299-4765-ac08-acb49f93f892";
        public const string Ssh = "cc35057c-aca8-499c-b127-ae4cf978f238";
    }

    // Settings in HKLM\SOFTWARE\pGina3 or in the key of a plugin.
    class Settings
    {
        public const string RootKey = @"SOFTWARE\pGina3";
        private readonly string m_key;

        public Settings(string plugin = null)
        {
            m_key = plugin == null ? RootKey : RootKey + @"\Plugins\" + plugin;
        }

        public Settings Set(string name, object value)
        {
            using (RegistryKey k = Registry.LocalMachine.CreateSubKey(m_key))
                k.SetValue(name, value);
            return this;
        }

        public Settings List(string name, params string[] values) { return Set(name, values); }

        public Settings Secret(string name, string value)
        {
            byte[] data = ProtectedData.Protect(Encoding.Default.GetBytes(value), null, DataProtectionScope.LocalMachine);
            return Set(name, Convert.ToBase64String(data));
        }

        public object Get(string name)
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(m_key))
                return k == null ? null : k.GetValue(name);
        }

        public string Text(string name)
        {
            object v = Get(name);
            if (v is string[]) return string.Join("|", (string[])v);
            return v == null ? null : v.ToString();
        }

        public string[] Items(string name) { return Get(name) as string[] ?? new string[0]; }

        public string SecretText(string name)
        {
            string v = Get(name) as string;
            if (v == null) return null;
            return Encoding.Default.GetString(ProtectedData.Unprotect(Convert.FromBase64String(v), null, DataProtectionScope.LocalMachine));
        }

        public void Delete(string name)
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(m_key, true))
                if (k != null) k.DeleteValue(name, false);
        }
    }

    // Copy of all settings, to start every section from the same state.
    class SettingsSnapshot
    {
        private class Entry { public string Key, Name; public object Value; public RegistryValueKind Kind; }
        private readonly List<Entry> m_entries = new List<Entry>();

        public static SettingsSnapshot Take()
        {
            SettingsSnapshot s = new SettingsSnapshot();
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(Settings.RootKey))
                Collect(k, "", s.m_entries);
            return s;
        }

        private static void Collect(RegistryKey k, string path, List<Entry> list)
        {
            foreach (string n in k.GetValueNames())
                list.Add(new Entry { Key = path, Name = n, Value = k.GetValue(n, null, RegistryValueOptions.DoNotExpandEnvironmentNames), Kind = k.GetValueKind(n) });
            foreach (string sub in k.GetSubKeyNames())
                using (RegistryKey c = k.OpenSubKey(sub))
                    Collect(c, path.Length == 0 ? sub : path + "\\" + sub, list);
        }

        public Dictionary<string, string> AsText()
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Entry e in m_entries)
            {
                string v = e.Value is string[] ? string.Join("|", (string[])e.Value) : e.Value is byte[] ? Convert.ToBase64String((byte[])e.Value) : Convert.ToString(e.Value);
                d[e.Key + "\\" + e.Name] = v;
            }
            return d;
        }

        // Restores the saved values and removes the optional settings written since.
        // Default settings that a plugin wrote later stay, because the plugin needs them.
        public void Restore()
        {
            HashSet<string> known = new HashSet<string>(m_entries.Select(e => e.Key + "\\" + e.Name), StringComparer.OrdinalIgnoreCase);
            Registry.LocalMachine.DeleteSubKeyTree(Settings.RootKey + "\\" + PGina.CacheKey, false);
            foreach (Entry e in Take().m_entries)
            {
                if (known.Contains(e.Key + "\\" + e.Name)) continue;
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(Full(e.Key), true))
                {
                    Guid g;
                    if (e.Key.Length == 0 && Guid.TryParse(e.Name, out g)) k.SetValue(e.Name, 0);
                    else if (PGina.Written.Contains(e.Name)) k.DeleteValue(e.Name, false);
                }
            }
            foreach (Entry e in m_entries)
                using (RegistryKey k = Registry.LocalMachine.CreateSubKey(Full(e.Key)))
                    k.SetValue(e.Name, e.Value, e.Kind);
        }

        private static string Full(string key) { return key.Length == 0 ? Settings.RootKey : Settings.RootKey + "\\" + key; }
    }

    static class PGina
    {
        public static readonly string InstallDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "pGina");
        public static readonly Settings Global = new Settings();
        public const string CacheKey = "OfflineLogonCache";

        // Settings without a default in the registry.
        public static readonly HashSet<string> Written = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ProtectExistingAccounts", "ProtectedAccounts", "AllowedExistingAccounts", "KeepUnchangedPassword",
            "SecureRandomPasswords", "ManagedAccounts", "WarnBeforeLogoff", "WarningMinutes", "WarningTitle", "WarningMessage",
            "MessageAuthenticator", "GroupMapping", "GroupMappingRules", "NestedAdGroups", "UsePasswordModifyOperation",
            "EscapeUsernames", "DetailedAdErrors", "UseModernConnector", "VerifyServerCertificate", "SkipRevocationCheck", "AllowPublicKeyRetrieval",
            "AcceptModernHashes", "UseNullForOpenSessions"
        };

        public static string LogFile;
        public static string HostLog = "";
        public static string TakeHostLog() { string s = HostLog; HostLog = ""; return s; }

        public static Settings Of(string plugin) { return new Settings(plugin); }

        // ---- installation and service ----

        public static int Install(string installer, string options = "")
        {
            return Machine.Execute(installer, ("/S " + options).Trim());
        }

        public static int Uninstall()
        {
            SaveLogs();
            string exe = Path.Combine(InstallDir, "pGina-Uninstall.exe");
            if (!File.Exists(exe)) return 0;
            int rc = Machine.Execute(exe, "/S _?=" + InstallDir);
            Util.WaitFor(() => !ServiceExists(), 30);
            WaitForExit();
            try { File.Delete(exe); Directory.Delete(InstallDir, true); } catch (Exception) { }
            return rc;
        }

        private static int m_logCopies;
        public static void SaveLogs()
        {
            string dir = Path.Combine(InstallDir, "log");
            if (Program.OutputDir == null || !Directory.Exists(dir)) return;
            string target = Path.Combine(Program.OutputDir, "pgina-" + (++m_logCopies));
            Directory.CreateDirectory(target);
            foreach (string f in Directory.GetFiles(dir))
                try { File.WriteAllBytes(Path.Combine(target, Path.GetFileName(f)), ReadShared(f, 0)); } catch (Exception) { }
        }

        public static bool ServiceExists()
        {
            return ServiceController.GetServices().Any(s => s.ServiceName == "pGina");
        }

        public static bool ServiceReady(int seconds = 90)
        {
            return Util.WaitFor(delegate
            {
                using (ServiceController s = new ServiceController("pGina"))
                    return s.Status == ServiceControllerStatus.Running && PipeClient.Ping();
            }, seconds);
        }

        private static void WaitForExit()
        {
            Util.WaitFor(() => Process.GetProcessesByName("pGina.Service.ServiceHost").Length == 0, 30);
        }

        public static void StopService()
        {
            using (ServiceController s = new ServiceController("pGina"))
            {
                if (s.Status != ServiceControllerStatus.Stopped)
                {
                    if (s.Status != ServiceControllerStatus.StopPending) s.Stop();
                    s.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(60));
                }
            }
            WaitForExit();
        }

        public static void StartService()
        {
            using (ServiceController s = new ServiceController("pGina"))
                if (s.Status == ServiceControllerStatus.Stopped) s.Start();
            if (!ServiceReady()) throw new Exception("The pGina service doesn't start.");
        }

        public static void RestartService()
        {
            StopService();
            StartService();
        }

        public static ProcessResult InstallUtil(params string[] args)
        {
            return Machine.Run(Path.Combine(InstallDir, "pGina.InstallUtil.exe"),
                string.Join(" ", args.Select(a => "\"" + a + "\"").ToArray()), 120, InstallDir);
        }

        // ---- plugin chain ----

        private static readonly string[] Stages = { "IPluginAuthentication", "IPluginAuthorization", "IPluginAuthenticationGateway", "IPluginEventNotifications", "IPluginChangePassword" };
        private static readonly int[] Bits = { 2, 4, 8, 16, 32 };

        public class Chain
        {
            internal readonly string[][] Lists = { new string[0], new string[0], new string[0], new string[0], new string[0] };
            public Chain Auth(params string[] p) { Lists[0] = p; return this; }
            public Chain Authz(params string[] p) { Lists[1] = p; return this; }
            public Chain Gateway(params string[] p) { Lists[2] = p; return this; }
            public Chain Notify(params string[] p) { Lists[3] = p; return this; }
            public Chain ChangePassword(params string[] p) { Lists[4] = p; return this; }
        }

        public static Chain Use() { return new Chain(); }

        public static void Enable(Chain chain)
        {
            Dictionary<string, int> masks = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            using (RegistryKey k = Registry.LocalMachine.CreateSubKey(Settings.RootKey))
            {
                foreach (string n in k.GetValueNames())
                {
                    Guid g;
                    if (Guid.TryParse(n, out g)) masks[n] = 0;
                }
                masks[Plugin.LocalMachine] = 0;
                for (int i = 0; i < Stages.Length; i++)
                {
                    foreach (string p in chain.Lists[i])
                    {
                        int m;
                        masks.TryGetValue(p, out m);
                        masks[p] = m | Bits[i];
                    }
                    k.SetValue(Stages[i] + "_Order", chain.Lists[i]);
                }
                foreach (KeyValuePair<string, int> kv in masks) k.SetValue(kv.Key, kv.Value);
            }
        }

        // ---- log ----

        private static string CurrentLog
        {
            get { return LogFile ?? Path.Combine(InstallDir, @"log\pGina.Service.ServiceHost_log.txt"); }
        }

        private static byte[] ReadShared(string file, long offset)
        {
            using (FileStream f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (offset > f.Length) offset = 0;
                f.Position = offset;
                MemoryStream m = new MemoryStream();
                f.CopyTo(m);
                return m.ToArray();
            }
        }

        public static long LogMark()
        {
            try { FileInfo f = new FileInfo(CurrentLog); return f.Exists ? f.Length : 0; }
            catch (Exception) { return 0; }
        }

        public static string LogSince(long mark)
        {
            return File.Exists(CurrentLog) ? Encoding.UTF8.GetString(ReadShared(CurrentLog, mark)) : "";
        }

        public static bool Logged(long mark, string text, int seconds = 5)
        {
            return Util.WaitFor(() => LogSince(mark).IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0, seconds);
        }

        // ---- offline logon cache ----

        private static readonly byte[] CacheEntropy = Encoding.ASCII.GetBytes("pGina Plus offline logon cache");

        private static string CacheName(string user)
        {
            using (SHA256 sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(user.Trim().ToUpperInvariant()))).Replace("-", "");
        }

        public static byte[] CachedBytes(string user)
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(Settings.RootKey + "\\" + CacheKey))
                return k == null ? null : k.GetValue(CacheName(user)) as byte[];
        }

        public static bool Cached(string user) { return CachedBytes(user) != null; }

        public static string CachedText(string user)
        {
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(CachedBytes(user), CacheEntropy, DataProtectionScope.LocalMachine));
        }

        public static void AgeCache(string user, int days)
        {
            XElement e = XElement.Parse(CachedText(user));
            e.SetAttributeValue("created", DateTime.UtcNow.AddDays(-days).Ticks.ToString(CultureInfo.InvariantCulture));
            byte[] data = ProtectedData.Protect(Encoding.UTF8.GetBytes(e.ToString(SaveOptions.DisableFormatting)), CacheEntropy, DataProtectionScope.LocalMachine);
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(Settings.RootKey + "\\" + CacheKey, true))
                k.SetValue(CacheName(user), data, RegistryValueKind.Binary);
        }

        // Group rules of the LDAP and MySQL plugins.
        public static string AllowMembers(string group) { return group + "\n0\n1"; }
        public const string DenyAll = "\n2\n0";
        public static string MapGroup(string group, string local) { return group + "\n0\n" + local; }
    }
}
