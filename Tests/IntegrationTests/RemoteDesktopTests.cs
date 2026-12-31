using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace pGina.IntegrationTests
{
    // Opens a real Windows session through the credential provider, with a Remote
    // Desktop connection to this computer, and waits for the Session Limit warning.
    static class RemoteDesktopTests
    {
        private const string User = "pgtrdp";
        private const string Title = "pGina test warning";
        private const string TaskName = "pGinaIntegrationTestWatcher";
        private const string TerminalServer = @"SYSTEM\CurrentControlSet\Control\Terminal Server";
        private const string RdpTcp = TerminalServer + @"\WinStations\RDP-Tcp";
        private const string Policy = @"SOFTWARE\Policies\Microsoft\Windows NT\Terminal Services";
        private const int Limit = 2;

        private static HttpAuthServer m_http;
        private static string m_dir;
        private static FreeRdpClient m_client;
        private static readonly List<Action> m_undo = new List<Action>();

        public static void Run(TestRunner t)
        {
            using (m_http = new HttpAuthServer())
            {
                try
                {
                    if (!t.Run("Install", r => ServiceTests.Install(r, Program.Installer))) return;
                    if (!t.Run("Prepare Remote Desktop", Prepare)) return;
                    t.Run("Rejected Remote Desktop logon", Rejected);
                    t.Run("Remote Desktop logon and Session Limit warning", Logon);
                }
                finally
                {
                    Disconnect();
                    int s = Sessions.Find(User);
                    if (s >= 0) { Sessions.Logoff(s); Util.WaitFor(() => Sessions.Find(User) < 0, 60); }
                    Machine.Run("schtasks.exe", "/delete /tn " + TaskName + " /f", 30);
                    Linux.Stop();
                    for (int i = m_undo.Count - 1; i >= 0; i--)
                        try { m_undo[i](); } catch (Exception e) { Console.WriteLine("Cleanup failed: " + e.Message); }
                    if (m_dir != null)
                        try { Directory.Delete(m_dir, true); } catch (Exception) { }
                }
            }
        }

        private static void SetDword(string key, string name, int value)
        {
            object old;
            using (RegistryKey k = Registry.LocalMachine.CreateSubKey(key))
            {
                old = k.GetValue(name);
                k.SetValue(name, value, RegistryValueKind.DWord);
            }
            m_undo.Add(delegate
            {
                using (RegistryKey k = Registry.LocalMachine.CreateSubKey(key))
                    if (old == null) k.DeleteValue(name, false); else k.SetValue(name, old, RegistryValueKind.DWord);
            });
        }

        private static void Prepare(TestRunner t)
        {
            t.Info(Sessions.Describe());
            t.Info("test process runs in session " + Process.GetCurrentProcess().SessionId + ", interactive: " + Environment.UserInteractive);

            SetDword(TerminalServer, "fDenyTSConnections", 0);
            SetDword(TerminalServer, "fSingleSessionPerUser", 0);
            // without Network Level Authentication, so that a new user reaches the logon screen
            SetDword(RdpTcp, "UserAuthentication", 0);
            SetDword(Policy, "fDenyTSConnections", 0);
            SetDword(Policy, "UserAuthentication", 0);
            SetDword(Policy, "fPromptForPassword", 0);
            Machine.Run("netsh.exe", "advfirewall firewall add rule name=" + TaskName + " dir=in action=allow protocol=TCP localport=3389", 30);
            m_undo.Add(() => Machine.Run("netsh.exe", "advfirewall firewall delete rule name=" + TaskName, 30));
            using (ServiceController s = new ServiceController("TermService"))
            {
                if (s.Status == ServiceControllerStatus.Stopped) s.Start();
                s.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(60));
            }
            t.Require("Remote Desktop listens on port 3389", Util.WaitFor(() => Listening("127.0.0.1"), 60));

            // a watcher in the user's session reports the warning dialog
            m_dir = Path.Combine(Environment.GetEnvironmentVariable("PUBLIC") ?? @"C:\Users\Public", "pgina-it-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(m_dir);
            Machine.Run("icacls.exe", "\"" + m_dir + "\" /grant *S-1-5-32-545:(OI)(CI)M", 30);
            string exe = Path.Combine(m_dir, "watcher.exe");
            File.Copy(Assembly.GetExecutingAssembly().Location, exe);
            string xml = Program.WorkFile("task.xml",
                "<?xml version=\"1.0\" encoding=\"UTF-16\"?>" +
                "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">" +
                "<Triggers><LogonTrigger><Enabled>true</Enabled></LogonTrigger></Triggers>" +
                "<Principals><Principal id=\"Author\"><GroupId>S-1-5-32-555</GroupId><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>" +
                "<Settings><MultipleInstancesPolicy>Parallel</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>" +
                "<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT15M</ExecutionTimeLimit><Priority>4</Priority></Settings>" +
                "<Actions Context=\"Author\"><Exec><Command>" + SecurityElement.Escape(exe) + "</Command><Arguments>watch &quot;" +
                SecurityElement.Escape(m_dir) + "&quot; &quot;" + Title + "&quot;</Arguments></Exec></Actions></Task>");
            File.WriteAllText(xml, File.ReadAllText(xml), Encoding.Unicode);
            ProcessResult r = Machine.Run("schtasks.exe", "/create /tn " + TaskName + " /xml \"" + xml + "\" /f", 30);
            t.Require("watcher task created", r.ExitCode == 0, r.Output);

            m_http.Configure();
            PGina.Global.Set("AuditEvents", true);
            PGina.Of(Plugin.SessionLimit).Set("GlobalLimit", Limit).Set("WarnBeforeLogoff", true)
                .Set("WarningMinutes", "5").Set("WarningTitle", Title).Set("WarningMessage", "pgtwarning %m of %l");
            PGina.Enable(PGina.Use().Auth(Plugin.HttpAuth).Gateway(Plugin.HttpAuth, Plugin.LocalMachine).Notify(Plugin.SessionLimit));
            PGina.RestartService();
        }

        private static bool Listening(string host)
        {
            using (TcpClient c = new TcpClient())
            {
                c.Connect(host, 3389);
                return true;
            }
        }

        // ---- clients ----

        private static void Disconnect()
        {
            if (m_client == null) return;
            try { m_client.Dispose(); } catch (Exception) { }
            m_client = null;
        }

        // Connects and waits until the logon screen passes the credentials to the service.
        private static bool Connect(TestRunner t, string password, long mark)
        {
            Func<bool> arrived = () => PGina.LogSince(mark).Contains("Processing LoginRequest for: " + User + " ");
            Disconnect();
            m_client = new FreeRdpClient(User, password);
            if (WaitForArrival(arrived, 90)) return true;
            t.Info("no logon request: " + m_client.State());
            m_client.Screenshot("no-logon");
            return false;
        }

        private static bool WaitForArrival(Func<bool> arrived, int seconds)
        {
            Stopwatch w = Stopwatch.StartNew();
            while (w.Elapsed.TotalSeconds < seconds)
            {
                if (arrived()) return true;
                if (w.Elapsed.TotalSeconds > 5 && m_client.Closed) return arrived();
                Thread.Sleep(500);
            }
            return false;
        }

        // ---- tests ----

        private static void Rejected(TestRunner t)
        {
            m_http.Add(User, "Users", "Remote Desktop Users");
            long mark = PGina.LogMark(), events = Machine.EventMark();
            t.Require("logon screen passes the credentials to pGina", Connect(t, "wrong-password", mark));
            AuditEvent e = Machine.LastAudit(events);
            t.Equal("failure event", 4101, e.Id);
            t.Equal("logon type", "Login", e.Field("Type"));
            Thread.Sleep(5000);
            m_client.Screenshot("rejected");
            t.Check("no session opened", Sessions.Find(User) < 0);
            t.Check("no account created", !Machine.UserExists(User));
            Disconnect();
            Thread.Sleep(3000);
        }

        private static void Logon(TestRunner t)
        {
            string pw = m_http.PasswordOf(User);
            long mark = PGina.LogMark(), events = Machine.EventMark();
            t.Require("logon screen passes the credentials to pGina", Connect(t, pw, mark));
            Match m = Regex.Match(PGina.LogSince(mark), "Processing LoginRequest for: " + User + " in session: (\\d+) reason: (\\w+)");
            t.Require("logon request in the log", m.Success);
            int session = int.Parse(m.Groups[1].Value);
            t.Equal("logon type", "Login", m.Groups[2].Value);
            t.Equal("success event", 4100, Machine.LastAudit(events).Id);

            bool opened = Util.WaitFor(() => Sessions.Find(User) >= 0, 120);
            if (!opened) { t.Info(m_client.State()); t.Info(Sessions.Describe()); m_client.Screenshot("no-session"); }
            t.Require("Windows opens a session", opened);
            t.Equal("session matches the logon request", session, Sessions.Find(User));
            t.Check("account created", Machine.UserExists(User));
            t.Check("user is in Remote Desktop Users", Machine.InGroup(User, "Remote Desktop Users"));
            t.Check("service receives the logon", PGina.Logged(mark, "SessionChange: " + session + " -> SessionLogon", 60));
            t.Equal("service knows the user of the session", User, PipeClient.SessionUser(session));
            t.Require("Session Limit tracks the session", PGina.Logged(mark, "LogonEvent: " + session, 30));
            t.Check("program starts in the session", Util.WaitFor(() => File.Exists(Path.Combine(m_dir, "started.txt")), 120),
                Machine.Run("schtasks.exe", "/query /tn " + TaskName + " /v /fo list", 30).Output);

            t.Require("Session Limit warns the user", PGina.Logged(mark, "Warning session " + session + ":", 90));
            t.Check("warning was sent", !PGina.Logged(mark, "Unable to show the warning", 2));
            string seen = Path.Combine(m_dir, "seen.txt");
            bool shown = Util.WaitFor(() => File.Exists(seen), 30);
            m_client.Screenshot("warning");
            if (t.Check("warning appears on the user's desktop", shown, Read(Path.Combine(m_dir, "windows.txt"))))
            {
                string text = Read(seen);
                t.Info(text.Replace("\r\n", " | "));
                t.Check("warning shows the formatted message", Regex.IsMatch(text, "pgtwarning [12] of " + Limit), text);
            }
            string shot = Path.Combine(m_dir, "warning.png");
            if (Util.WaitFor(() => File.Exists(shot), 5)) File.Copy(shot, Path.Combine(Program.OutputDir, "desktop-warning.png"), true);

            t.Require("Session Limit logs the session off", PGina.Logged(mark, "Logging off session " + session, (Limit + 1) * 60 + 30));
            t.Check("logoff succeeded", PGina.Logged(mark, "Log off successful.", 60));
            t.Check("service receives the logoff", PGina.Logged(mark, "SessionChange: " + session + " -> SessionLogoff", 90));
            t.Check("Session Limit forgets the session", PGina.Logged(mark, "LogoffEvent: " + session, 30));
            t.WaitFor("session is gone", () => Sessions.Find(User) < 0, 60);
            t.Equal("warned once", 1, Regex.Matches(PGina.LogSince(mark), "Warning session " + session + ":").Count);
            Disconnect();
        }

        private static string Read(string file)
        {
            try { return File.ReadAllText(file); } catch (Exception) { return ""; }
        }

        // ---- inside the user's session ----

        public static int Watch(string dir, string title)
        {
            if (!string.Equals(Environment.UserName, User, StringComparison.OrdinalIgnoreCase)) return 0;
            File.WriteAllText(Path.Combine(dir, "started.txt"), Process.GetCurrentProcess().SessionId.ToString());
            Stopwatch w = Stopwatch.StartNew();
            while (w.Elapsed.TotalMinutes < 10)
            {
                List<KeyValuePair<IntPtr, string>> windows = Windows.TopLevel();
                foreach (KeyValuePair<IntPtr, string> win in windows.Where(x => x.Value == title))
                {
                    Thread.Sleep(1000);
                    string text = string.Join("\r\n", Windows.ChildTexts(win.Key).ToArray());
                    try { Windows.SaveScreen(Path.Combine(dir, "warning.png")); } catch (Exception) { }
                    File.WriteAllText(Path.Combine(dir, "seen.tmp"), text);
                    File.Move(Path.Combine(dir, "seen.tmp"), Path.Combine(dir, "seen.txt"));
                    return 0;
                }
                File.WriteAllText(Path.Combine(dir, "windows.txt"), "windows: " + string.Join(", ", windows.Select(x => x.Value).ToArray()));
                Thread.Sleep(1000);
            }
            return 1;
        }
    }

    // FreeRDP in WSL, on a virtual X display.  It connects from another address
    // and sends the credentials without Network Level Authentication.
    class FreeRdpClient : IDisposable
    {
        private static bool m_installed;
        private readonly Process m_process;
        private readonly StringBuilder m_output = new StringBuilder();

        private static ProcessResult Bash(string script, int timeout = 120)
        {
            string file = Program.WorkFile("rdp-" + Guid.NewGuid().ToString("N") + ".sh", script.Replace("\r\n", "\n"));
            return Linux.Try("bash", "\"" + Linux.ToLinux(file) + "\"", timeout);
        }

        public FreeRdpClient(string user, string password)
        {
            if (!m_installed)
            {
                Linux.Start();
                ProcessResult r = Bash("export DEBIAN_FRONTEND=noninteractive\napt-get -o Acquire::Retries=3 update -q >/dev/null && " +
                    "apt-get -o Acquire::Retries=3 install -y -q --no-install-recommends freerdp3-x11 xvfb x11-apps imagemagick >/tmp/apt.log 2>&1 || { tail -20 /tmp/apt.log; exit 1; }\n" +
                    "(Xvfb :99 -screen 0 1024x768x24 >/dev/null 2>&1 &) ; sleep 2\n", 900);
                if (r.ExitCode != 0) throw new Exception("FreeRDP installation failed: " + r.Output);
                m_installed = true;
            }
            string script = "host=$(ip route show default | awk '{print $3}')\n" +
                "export DISPLAY=:99 HOME=/root\n" +
                "exec xfreerdp3 /v:$host /u:" + user + " /p:'" + password + "' /sec:tls /cert:ignore /size:1024x768 /log-level:INFO\n";
            string file = Program.WorkFile("freerdp.sh", script);
            m_process = Process.Start(new ProcessStartInfo("wsl.exe", "-d " + Linux.Distro + " -u root --exec bash \"" + Linux.ToLinux(file) + "\"")
            {
                UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
            });
            DataReceivedEventHandler h = delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (m_output) m_output.AppendLine(e.Data); };
            m_process.OutputDataReceived += h;
            m_process.ErrorDataReceived += h;
            m_process.BeginOutputReadLine();
            m_process.BeginErrorReadLine();
        }

        public bool Closed { get { return m_process.HasExited; } }

        public string State()
        {
            lock (m_output)
            {
                string s = m_output.ToString();
                return (m_process.HasExited ? "exited: " : "running: ") + (s.Length > 3000 ? s.Substring(s.Length - 3000) : s);
            }
        }

        public void Screenshot(string name)
        {
            string target = Linux.ToLinux(Path.Combine(Program.OutputDir, name + ".png"));
            Bash("xwd -root -display :99 | convert xwd:- '" + target + "'\n", 30);
        }

        public void Dispose()
        {
            Bash("pkill xfreerdp3; true\n", 30);
            if (!m_process.WaitForExit(10000)) m_process.Kill();
            m_process.Dispose();
        }
    }

    static class Sessions
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct WTS_SESSION_INFO { public int Id; public IntPtr Name; public int State; }

        [DllImport("wtsapi32.dll", SetLastError = true)]
        private static extern bool WTSEnumerateSessionsW(IntPtr server, int reserved, int version, out IntPtr info, out int count);
        [DllImport("wtsapi32.dll", SetLastError = true)]
        private static extern bool WTSQuerySessionInformationW(IntPtr server, int session, int info, out IntPtr buffer, out int bytes);
        [DllImport("wtsapi32.dll")]
        private static extern void WTSFreeMemory(IntPtr p);
        [DllImport("wtsapi32.dll")]
        private static extern bool WTSLogoffSession(IntPtr server, int session, bool wait);

        private static Dictionary<int, string> All()
        {
            Dictionary<int, string> d = new Dictionary<int, string>();
            IntPtr p; int n;
            if (!WTSEnumerateSessionsW(IntPtr.Zero, 0, 1, out p, out n)) return d;
            int size = Marshal.SizeOf(typeof(WTS_SESSION_INFO));
            for (int i = 0; i < n; i++)
            {
                WTS_SESSION_INFO s = (WTS_SESSION_INFO)Marshal.PtrToStructure(new IntPtr(p.ToInt64() + i * size), typeof(WTS_SESSION_INFO));
                IntPtr b; int len;
                string user = "";
                if (WTSQuerySessionInformationW(IntPtr.Zero, s.Id, 5, out b, out len)) { user = Marshal.PtrToStringUni(b); WTSFreeMemory(b); }
                d[s.Id] = user;
            }
            WTSFreeMemory(p);
            return d;
        }

        public static int Find(string user)
        {
            foreach (KeyValuePair<int, string> s in All())
                if (string.Equals(s.Value, user, StringComparison.OrdinalIgnoreCase)) return s.Key;
            return -1;
        }

        public static string Describe()
        {
            return "sessions: " + string.Join(", ", All().Select(s => s.Key + "=" + s.Value).ToArray());
        }

        public static void Logoff(int session) { WTSLogoffSession(IntPtr.Zero, session, false); }
    }

    static class Windows
    {
        private delegate bool EnumProc(IntPtr h, IntPtr p);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc f, IntPtr p);
        [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumProc f, IntPtr p);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr h, StringBuilder s, int max);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);

        private static string Text(IntPtr h)
        {
            StringBuilder s = new StringBuilder(1024);
            GetWindowText(h, s, s.Capacity);
            return s.ToString();
        }

        public static List<KeyValuePair<IntPtr, string>> TopLevel()
        {
            List<KeyValuePair<IntPtr, string>> list = new List<KeyValuePair<IntPtr, string>>();
            EnumWindows(delegate(IntPtr h, IntPtr p)
            {
                string s = IsWindowVisible(h) ? Text(h) : "";
                if (s.Length > 0) list.Add(new KeyValuePair<IntPtr, string>(h, s));
                return true;
            }, IntPtr.Zero);
            return list;
        }

        public static List<string> ChildTexts(IntPtr parent)
        {
            List<string> list = new List<string>();
            EnumChildWindows(parent, delegate(IntPtr h, IntPtr p)
            {
                string s = Text(h);
                if (s.Length > 0) list.Add(s);
                return true;
            }, IntPtr.Zero);
            return list;
        }

        public static void SaveScreen(string file)
        {
            Rectangle r = Screen.PrimaryScreen.Bounds;
            using (Bitmap b = new Bitmap(r.Width, r.Height))
            {
                using (Graphics g = Graphics.FromImage(b)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                b.Save(file, ImageFormat.Png);
            }
        }
    }
}
