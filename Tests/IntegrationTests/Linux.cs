using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace pGina.IntegrationTests
{
    // Ubuntu in WSL, where the test servers run.
    static class Linux
    {
        public const string Distro = "Ubuntu-24.04";
        private static Process m_keepAlive;
        private static string m_script;
        public static string Address;

        private static string Wsl(string args) { return "-d " + Distro + " -u root --exec " + args; }

        public static string ToLinux(string path)
        {
            path = Path.GetFullPath(path);
            return "/mnt/" + char.ToLowerInvariant(path[0]) + path.Substring(2).Replace('\\', '/');
        }

        public static void Start()
        {
            Environment.SetEnvironmentVariable("WSL_UTF8", "1");
            string list = Machine.Run("wsl.exe", "--list --quiet", 60).Output.Replace("\0", "");
            if (!list.Split('\n').Any(l => l.Trim() == Distro))
            {
                Console.WriteLine("        installing " + Distro + " in WSL");
                ProcessResult i = Machine.Run("wsl.exe", "--install --distribution " + Distro + " --no-launch", 900, null, true);
                if (i.ExitCode != 0) throw new Exception("WSL installation failed (" + i.ExitCode + "): " + i.Output);
            }
            // WSL stops the distribution, and the servers in it, when no wsl.exe is attached
            m_keepAlive = Process.Start(new ProcessStartInfo("wsl.exe", Wsl("sleep infinity")) { UseShellExecute = false, CreateNoWindow = true });
            string output = null;
            if (!Util.WaitFor(delegate
            {
                output = Machine.Run("wsl.exe", Wsl("hostname -I"), 120).Output.Trim();
                Address = output.Split(' ').FirstOrDefault(a => a.Count(c => c == '.') == 3);
                return Address != null;
            }, 120))
                throw new Exception("WSL doesn't start: " + output);
        }

        public static void UseScript(string file)
        {
            // a Windows checkout may have CRLF line ends
            m_script = ToLinux(Program.WorkFile("servers.sh", File.ReadAllText(file).Replace("\r\n", "\n")));
        }

        public static ProcessResult Try(string command, string args, int timeout = 120, bool echo = false)
        {
            return Machine.Run("wsl.exe", Wsl(command + " " + args), timeout, null, echo);
        }

        public static string Script(string command, params string[] args)
        {
            bool setup = command == "setup";
            ProcessResult r = Try("bash", "\"" + m_script + "\" " + command + " " + string.Join(" ", args.Select(Quote).ToArray()),
                setup ? 1200 : 120, setup);
            if (r.ExitCode != 0) throw new Exception("servers.sh " + command + " failed (" + r.ExitCode + "): " + r.Output);
            return r.Output.Trim();
        }

        public static string Sql(string statement) { return Script("sql", statement); }

        private static string Quote(string a)
        {
            return "\"" + a.Replace("\"", "\\\"") + "\"";
        }

        public static void Stop()
        {
            if (m_keepAlive == null) return;
            try { if (!m_keepAlive.HasExited) m_keepAlive.Kill(); } catch (Exception) { }
            Machine.Run("wsl.exe", "--terminate " + Distro, 60);
            m_keepAlive = null;
        }
    }
}
