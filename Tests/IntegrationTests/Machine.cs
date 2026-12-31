using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace pGina.IntegrationTests
{
    class ProcessResult
    {
        public int ExitCode;
        public string Output = "";
    }

    class LocalUser
    {
        public string Name, Description, FullName;
        public uint PasswordAge;
    }

    class AuditEvent
    {
        public int Id;
        public string Text;
        public EventLogEntryType Type;

        public string Field(string name)
        {
            foreach (string line in Text.Split('\n'))
                if (line.StartsWith(name + ": ", StringComparison.Ordinal))
                    return line.Substring(name.Length + 2).TrimEnd('\r');
            return null;
        }
    }

    // Local accounts, processes and the event log of this computer.
    static class Machine
    {
        // Every account and group created by the tests has this prefix.
        public const string Prefix = "pgt";

        // ---- processes ----

        public static ProcessResult Run(string file, string arguments, int timeoutSeconds = 300, string directory = null, bool echo = false)
        {
            ProcessStartInfo info = new ProcessStartInfo(file, arguments)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            if (directory != null) info.WorkingDirectory = directory;
            StringBuilder output = new StringBuilder();
            DataReceivedEventHandler handler = delegate(object s, DataReceivedEventArgs e)
            {
                if (e.Data == null) return;
                lock (output)
                {
                    output.AppendLine(e.Data);
                    if (echo) Console.WriteLine("        | " + e.Data);
                }
            };
            using (Process p = Process.Start(info))
            {
                p.OutputDataReceived += handler;
                p.ErrorDataReceived += handler;
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                p.StandardInput.Close();
                ProcessResult r = new ProcessResult();
                if (p.WaitForExit(timeoutSeconds * 1000))
                {
                    // background children may keep the output open
                    Thread drain = new Thread(delegate() { p.WaitForExit(); });
                    drain.IsBackground = true;
                    drain.Start();
                    drain.Join(5000);
                    r.ExitCode = p.ExitCode;
                }
                else
                {
                    try { p.Kill(); } catch (Exception) { }
                    r.ExitCode = -1;
                    lock (output) output.AppendLine("TIMEOUT after " + timeoutSeconds + " s");
                }
                lock (output) r.Output += output.ToString();
                return r;
            }
        }

        // For installers, which have no console output.
        public static int Execute(string file, string arguments, int timeoutSeconds = 600)
        {
            using (Process p = Process.Start(new ProcessStartInfo(file, arguments) { UseShellExecute = false }))
            {
                if (p.WaitForExit(timeoutSeconds * 1000)) return p.ExitCode;
                try { p.Kill(); } catch (Exception) { }
                return -1;
            }
        }

        // ---- local accounts ----

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct USER_INFO_1
        {
            public string name, password;
            public uint password_age, priv;
            public string home_dir, comment;
            public uint flags;
            public string script_path;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct USER_INFO_10
        {
            public string name, comment, usr_comment, full_name;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct LOCALGROUP_INFO_0 { public string name; }

        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
        private static extern int NetUserAdd(string server, int level, ref USER_INFO_1 info, out int error);
        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
        private static extern int NetUserDel(string server, string user);
        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
        private static extern int NetUserGetInfo(string server, string user, int level, out IntPtr buffer);
        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
        private static extern int NetUserSetInfo(string server, string user, int level, ref IntPtr buffer, out int error);
        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
        private static extern int NetUserEnum(string server, int level, int filter, out IntPtr buffer, int max, out int read, out int total, IntPtr resume);
        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
        private static extern int NetUserGetLocalGroups(string server, string user, int level, int flags, out IntPtr buffer, int max, out int read, out int total);
        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
        private static extern int NetLocalGroupEnum(string server, int level, out IntPtr buffer, int max, out int read, out int total, IntPtr resume);
        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
        private static extern int NetLocalGroupAdd(string server, int level, ref LOCALGROUP_INFO_0 info, out int error);
        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
        private static extern int NetLocalGroupDel(string server, string group);
        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
        private static extern int NetLocalGroupAddMembers(string server, string group, int level, ref IntPtr member, int count);
        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
        private static extern int NetLocalGroupDelMembers(string server, string group, int level, ref IntPtr member, int count);
        [DllImport("netapi32.dll")]
        private static extern int NetApiBufferFree(IntPtr buffer);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool LogonUser(string user, string domain, string password, int type, int provider, out IntPtr token);
        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        private static void Ok(int rc, string what)
        {
            if (rc != 0) throw new Win32Exception(rc, what + " failed: " + new Win32Exception(rc).Message + " (" + rc + ")");
        }

        // 0 if Windows accepts the credentials, otherwise the error code.
        public static int Logon(string user, string domain, string password)
        {
            IntPtr token;
            // LOGON32_LOGON_INTERACTIVE, as the logon screen does
            if (!LogonUser(user, string.IsNullOrEmpty(domain) ? "." : domain, password, 2, 0, out token))
                return Marshal.GetLastWin32Error();
            CloseHandle(token);
            return 0;
        }

        public static bool Accepts(string user, string password)
        {
            return Logon(user, ".", password) == 0;
        }

        public static void CreateUser(string name, string password, string description = "created by the test")
        {
            USER_INFO_1 u = new USER_INFO_1 { name = name, password = password, priv = 1, comment = description, flags = 0x1 | 0x10000 };
            int error;
            Ok(NetUserAdd(null, 1, ref u, out error), "NetUserAdd " + name);
            AddToGroup(name, "Users");
        }

        private static T GetInfo<T>(string name, int level, out bool found)
        {
            IntPtr b;
            int rc = NetUserGetInfo(null, name, level, out b);
            found = rc != 2221;
            if (!found) return default(T);
            Ok(rc, "NetUserGetInfo " + name);
            try { return (T)Marshal.PtrToStructure(b, typeof(T)); }
            finally { NetApiBufferFree(b); }
        }

        public static LocalUser User(string name)
        {
            bool found;
            USER_INFO_1 a = GetInfo<USER_INFO_1>(name, 1, out found);
            if (!found) return null;
            USER_INFO_10 b = GetInfo<USER_INFO_10>(name, 10, out found);
            return new LocalUser { Name = a.name, Description = a.comment ?? "", FullName = b.full_name ?? "", PasswordAge = a.password_age };
        }

        public static bool UserExists(string name) { return User(name) != null; }

        public static string Sid(string name)
        {
            return new NTAccount(Environment.MachineName, name).Translate(typeof(SecurityIdentifier)).Value;
        }

        private static void SetText(string name, int level, string value)
        {
            IntPtr s = Marshal.StringToHGlobalUni(value);
            try
            {
                int error;
                Ok(NetUserSetInfo(null, name, level, ref s, out error), "NetUserSetInfo " + name);
            }
            finally { Marshal.FreeHGlobal(s); }
        }

        public static void SetDescription(string name, string text) { SetText(name, 1007, text); }
        public static void SetFullName(string name, string text) { SetText(name, 1011, text); }

        private static List<string> Names(IntPtr buffer, int count)
        {
            List<string> names = new List<string>();
            for (int i = 0; i < count; i++)
                names.Add(Marshal.PtrToStringUni(Marshal.ReadIntPtr(buffer, i * IntPtr.Size)));
            if (buffer != IntPtr.Zero) NetApiBufferFree(buffer);
            return names;
        }

        public static List<string> GroupsOf(string user)
        {
            IntPtr b; int read, total;
            int rc = NetUserGetLocalGroups(null, user, 0, 0, out b, -1, out read, out total);
            if (rc == 2221) return new List<string>();
            Ok(rc, "NetUserGetLocalGroups " + user);
            return Names(b, read);
        }

        public static bool InGroup(string user, string group)
        {
            return GroupsOf(user).Contains(group, StringComparer.OrdinalIgnoreCase);
        }

        public static void CreateGroup(string group)
        {
            LOCALGROUP_INFO_0 g = new LOCALGROUP_INFO_0 { name = group };
            int error;
            int rc = NetLocalGroupAdd(null, 0, ref g, out error);
            if (rc != 1379 && rc != 2223) Ok(rc, "NetLocalGroupAdd " + group);
        }

        public static void AddToGroup(string user, string group)
        {
            if (group.StartsWith(Prefix)) CreateGroup(group);
            IntPtr s = Marshal.StringToHGlobalUni(Environment.MachineName + "\\" + user);
            try
            {
                int rc = NetLocalGroupAddMembers(null, group, 3, ref s, 1);
                if (rc != 1378) Ok(rc, "NetLocalGroupAddMembers " + group);
            }
            finally { Marshal.FreeHGlobal(s); }
        }

        public static void RemoveFromGroup(string user, string group)
        {
            IntPtr s = Marshal.StringToHGlobalUni(Environment.MachineName + "\\" + user);
            try { Ok(NetLocalGroupDelMembers(null, group, 3, ref s, 1), "NetLocalGroupDelMembers " + group); }
            finally { Marshal.FreeHGlobal(s); }
        }

        public static void RemoveTestAccounts()
        {
            IntPtr b; int read, total;
            if (NetUserEnum(null, 0, 2, out b, -1, out read, out total, IntPtr.Zero) == 0)
                foreach (string n in Names(b, read).Where(n => n.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)))
                    NetUserDel(null, n);
            if (NetLocalGroupEnum(null, 0, out b, -1, out read, out total, IntPtr.Zero) == 0)
                foreach (string n in Names(b, read).Where(n => n.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)))
                    NetLocalGroupDel(null, n);
        }

        // ---- audit events ----

        public static long EventMark()
        {
            using (EventLog log = new EventLog("Application"))
            {
                int n = log.Entries.Count;
                return n == 0 ? 0 : log.Entries[n - 1].Index;
            }
        }

        public static List<AuditEvent> AuditEvents(long mark)
        {
            List<AuditEvent> result = new List<AuditEvent>();
            using (EventLog log = new EventLog("Application"))
            {
                for (int i = log.Entries.Count - 1; i >= 0; i--)
                {
                    EventLogEntry e = log.Entries[i];
                    if (e.Index <= mark) break;
                    if (e.Source != "pGinaAudit") continue;
                    result.Insert(0, new AuditEvent { Id = (int)(e.InstanceId & 0xffff), Text = string.Join("\n", e.ReplacementStrings), Type = e.EntryType });
                }
            }
            return result;
        }

        public static AuditEvent LastAudit(long mark)
        {
            AuditEvent e = null;
            Util.WaitFor(delegate { e = AuditEvents(mark).LastOrDefault(); return e != null; }, 10);
            return e ?? new AuditEvent { Text = "" };
        }

        // ---- certificates and host names ----

        public static void TrustRoot(string file, bool trust)
        {
            X509Certificate2 cert = new X509Certificate2(file);
            X509Store store = new X509Store(StoreName.Root, StoreLocation.LocalMachine);
            store.Open(OpenFlags.ReadWrite);
            try
            {
                if (trust) store.Add(cert); else store.Remove(cert);
            }
            finally { store.Close(); }
        }

        private static string HostsFile
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"drivers\etc\hosts"); }
        }

        public static void SetHosts(string address, params string[] names)
        {
            List<string> lines = File.Exists(HostsFile) ? File.ReadAllLines(HostsFile).Where(l => !l.EndsWith("# pgina-test")).ToList() : new List<string>();
            if (address != null)
                foreach (string n in names) lines.Add(address + " " + n + " # pgina-test");
            File.WriteAllLines(HostsFile, lines.ToArray());
            Run("ipconfig.exe", "/flushdns", 30);
        }
    }
}
