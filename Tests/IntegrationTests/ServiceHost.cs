using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.ServiceProcess;

namespace pGina.IntegrationTests
{
    // Runs the pGina service code in a child process, so that the tests can deliver
    // logon and logoff events that only Windows sends to the installed service.
    class ServiceHost : IDisposable
    {
        private const string ExeName = "pGina.TestHost";
        private Process m_process;
        private long m_mark;

        public static ServiceHost Start()
        {
            PGina.StopService();
            string exe = Path.Combine(PGina.InstallDir, ExeName + ".exe");
            File.Copy(Assembly.GetExecutingAssembly().Location, exe, true);
            File.Copy(Path.Combine(PGina.InstallDir, "pGina.Service.ServiceHost.exe.config"), exe + ".config", true);
            ServiceHost h = new ServiceHost();
            PGina.LogFile = Path.Combine(PGina.InstallDir, @"log\" + ExeName + "_log.txt");
            h.m_mark = PGina.LogMark();
            h.m_process = Process.Start(new ProcessStartInfo(exe, "host")
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                WorkingDirectory = PGina.InstallDir,
                CreateNoWindow = true
            });
            // log4net writes to the console too, so the output must be read all the time
            h.m_process.OutputDataReceived += delegate(object s, DataReceivedEventArgs e)
            {
                if (e.Data == null) h.m_answers.CompleteAdding();
                else if (e.Data.StartsWith("HOST:")) h.m_answers.Add(e.Data);
            };
            h.m_process.BeginOutputReadLine();
            try
            {
                h.Expect("READY");
                if (!Util.WaitFor(PipeClient.Ping, 30)) throw new Exception("The hosted service doesn't answer.");
            }
            catch (Exception) { h.Dispose(); throw; }
            return h;
        }

        private readonly BlockingCollection<string> m_answers = new BlockingCollection<string>();

        private void Expect(string what)
        {
            string line;
            if (!m_answers.TryTake(out line, 90000) || line != "HOST:" + what)
                throw new Exception("The hosted service failed: " + (line ?? "no answer"));
        }

        public void Notify(SessionChangeReason reason, int session = PipeClient.DefaultSession)
        {
            Send((int)reason + " " + session);
            Expect("DONE");
        }

        // StandardInput may start with a byte order mark, depending on the console code page
        private void Send(string line)
        {
            byte[] data = System.Text.Encoding.ASCII.GetBytes(line + "\n");
            Stream s = m_process.StandardInput.BaseStream;
            s.Write(data, 0, data.Length);
            s.Flush();
        }

        public void Dispose()
        {
            try
            {
                Send("stop");
            }
            catch (IOException) { }
            if (!m_process.WaitForExit(20000)) { m_process.Kill(); m_process.WaitForExit(20000); }
            m_process.Dispose();
            PGina.HostLog += PGina.LogSince(m_mark);
            PGina.LogFile = null;
            File.Delete(Path.Combine(PGina.InstallDir, ExeName + ".exe"));
            File.Delete(Path.Combine(PGina.InstallDir, ExeName + ".exe.config"));
            PGina.StartService();
        }

        // ---- child process ----

        public static int RunChild()
        {
            try
            {
                Assembly impl = Assembly.LoadFrom(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pGina.Service.Impl.dll"));
                Type type = impl.GetType("pGina.Service.Impl.Service", true);
                object service = Activator.CreateInstance(type);
                type.GetMethod("Start").Invoke(service, null);
                Console.WriteLine("HOST:READY");
                string line;
                while ((line = Console.ReadLine()) != null)
                {
                    line = System.Text.RegularExpressions.Regex.Replace(line, "[^a-z0-9 ]", "");
                    if (line == "stop") break;
                    string[] parts = line.Split(' ');
                    object change = Activator.CreateInstance(typeof(SessionChangeDescription),
                        BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
                        new object[] { (SessionChangeReason)int.Parse(parts[0]), int.Parse(parts[1]) }, null);
                    type.GetMethod("SessionChange").Invoke(service, new[] { change });
                    Console.WriteLine("HOST:DONE");
                }
                type.GetMethod("Stop").Invoke(service, null);
                Environment.Exit(0);
                return 0;
            }
            catch (Exception e)
            {
                Console.WriteLine("HOST:ERROR " + e.ToString().Replace("\r\n", " | "));
                return 1;
            }
        }
    }
}
