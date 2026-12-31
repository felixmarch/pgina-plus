using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;

namespace pGina.IntegrationTests
{
    class AbortSection : Exception
    {
        public AbortSection(string message) : base(message) { }
    }

    class TestRunner
    {
        public static readonly bool InGitHub = Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true";
        private string m_section = "";
        public int Checks { get; private set; }
        public List<string> Failures { get; private set; }
        public Action BeforeSection;
        public Action OnHang;
        public int SectionLimitMinutes = 25;

        public TestRunner()
        {
            Failures = new List<string>();
        }

        public void Section(string name)
        {
            m_section = name;
            Console.WriteLine();
            Console.WriteLine("== " + name);
        }

        public void Pass(string name)
        {
            Checks++;
            Console.WriteLine("  ok    " + name);
        }

        public void Fail(string name, string detail)
        {
            Checks++;
            string text = string.IsNullOrEmpty(detail) ? name : name + ": " + detail;
            Failures.Add(m_section + ": " + text);
            Console.WriteLine("  FAIL  " + text);
            if (InGitHub)
                Console.WriteLine("::error title=" + m_section.Replace(",", " ").Replace(":", " ") + "::" +
                    text.Replace("%", "%25").Replace("\r", "").Replace("\n", "%0A"));
        }

        public bool Check(string name, bool ok, string detail = "")
        {
            if (ok) Pass(name); else Fail(name, detail);
            return ok;
        }

        // A failed check that makes the rest of the section pointless.
        public void Require(string name, bool ok, string detail = "")
        {
            if (!Check(name, ok, detail))
                throw new AbortSection(name);
        }

        public bool Equal<T>(string name, T expected, T actual)
        {
            return Check(name, EqualityComparer<T>.Default.Equals(expected, actual),
                string.Format("expected <{0}>, got <{1}>", expected, actual));
        }

        public bool Contains(string name, string expected, string actual)
        {
            return Check(name, actual != null && actual.IndexOf(expected, StringComparison.OrdinalIgnoreCase) >= 0,
                string.Format("expected <{0}> in <{1}>", expected, actual));
        }

        public bool WaitFor(string name, Func<bool> condition, int seconds = 30)
        {
            return Check(name, Util.WaitFor(condition, seconds), "not true after " + seconds + " s");
        }

        public void Info(string text)
        {
            Console.WriteLine("        " + text);
        }

        public bool Run(string name, Action<TestRunner> tests)
        {
            Section(name);
            int before = Failures.Count;
            long mark = PGina.LogMark();
            PGina.HostLog = "";
            Stopwatch watch = Stopwatch.StartNew();
            // a hang must not cost the whole job and its logs
            Timer watchdog = new Timer(delegate
            {
                Fail("section hangs", "still running after " + SectionLimitMinutes + " minutes");
                ShowLog(mark);
                try { PGina.SaveLogs(); if (OnHang != null) OnHang(); } catch (Exception) { }
                Environment.Exit(1);
            }, null, SectionLimitMinutes * 60000, Timeout.Infinite);
            try
            {
                if (BeforeSection != null) BeforeSection();
                tests(this);
            }
            catch (AbortSection)
            {
            }
            catch (Exception e)
            {
                Exception inner = e;
                while (inner is TargetInvocationException && inner.InnerException != null)
                    inner = inner.InnerException;
                Fail("unexpected exception", inner.ToString());
            }
            watchdog.Dispose();
            bool ok = Failures.Count == before;
            if (!ok)
                ShowLog(mark);
            Info(string.Format("({0:0.0} s)", watch.Elapsed.TotalSeconds));
            return ok;
        }

        private void ShowLog(long mark)
        {
            try
            {
                string text = PGina.LogSince(mark) + PGina.TakeHostLog();
                string[] lines = text.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .Where(l => l.IndexOf("IterateCleanupUsers", StringComparison.Ordinal) < 0).ToArray();
                if (lines.Length == 0) return;
                Console.WriteLine("  ---- pGina log of this section");
                foreach (string l in lines.Skip(Math.Max(0, lines.Length - 150)))
                    Console.WriteLine("  | " + l.TrimEnd());
            }
            catch (Exception e)
            {
                Info("log not available: " + e.Message);
            }
        }

        // The logon succeeded and Windows accepts the returned account and password.
        public LogonResult Accepted(string name, string user, string password, byte reason = PipeClient.ReasonLogin)
        {
            LogonResult r = PipeClient.Login(user, password, reason);
            if (!Check(name, r.Success, "rejected: " + r.Message))
                return r;
            int error = Machine.Logon(r.Username, r.Domain, r.Password);
            Check(name + ": Windows accepts the account", error == 0,
                string.Format("LogonUser({0}\\{1}) failed with error {2}", r.Domain, r.Username, error));
            return r;
        }

        public LogonResult Rejected(string name, string user, string password, string message = null)
        {
            LogonResult r = PipeClient.Login(user, password);
            if (Check(name, !r.Success, "accepted as " + r.Username) && message != null)
                Contains(name + ": message", message, r.Message);
            return r;
        }
    }

    static class Util
    {
        public static bool WaitFor(Func<bool> condition, int seconds)
        {
            Stopwatch watch = Stopwatch.StartNew();
            while (true)
            {
                try
                {
                    if (condition()) return true;
                }
                catch (Exception)
                {
                }
                if (watch.Elapsed.TotalSeconds >= seconds) return false;
                Thread.Sleep(500);
            }
        }

        private static int m_counter;
        private static readonly string m_salt = Guid.NewGuid().ToString("N").Substring(0, 8);

        // Passwords of the throwaway test accounts: complex, safe in JSON, XML and shells.
        public static string NewPassword()
        {
            return "Tq" + m_salt + "-" + Interlocked.Increment(ref m_counter) + "!x9";
        }
    }
}
