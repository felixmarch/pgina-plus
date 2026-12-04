using System;
using System.Collections.Generic;

namespace pGina.RegressionTests
{
    /// <summary>
    /// Minimal test runner: counts checks and failures and prints GitHub Actions
    /// error annotations when running in a workflow.
    /// </summary>
    class TestRunner
    {
        private readonly bool m_github = Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true";
        private string m_section = "";

        public int Checks { get; private set; }
        public List<string> Failures { get; private set; }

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
            if (m_github)
                Console.WriteLine("::error title=" + m_section + "::" + text.Replace("\r", "").Replace("\n", "%0A"));
        }

        public void Check(string name, bool ok, string detail)
        {
            if (ok) Pass(name); else Fail(name, detail);
        }

        public void Equal<T>(string name, T expected, T actual)
        {
            bool ok = EqualityComparer<T>.Default.Equals(expected, actual);
            Check(name, ok, string.Format("expected <{0}>, got <{1}>", expected, actual));
        }

        public void Info(string text)
        {
            Console.WriteLine("        " + text);
        }

        /// <summary>
        /// Runs a group of checks; an unexpected exception counts as one failure.
        /// </summary>
        public void Run(string name, Action<TestRunner> tests)
        {
            Section(name);
            try
            {
                tests(this);
            }
            catch (Exception e)
            {
                Exception inner = e;
                while (inner is System.Reflection.TargetInvocationException && inner.InnerException != null)
                    inner = inner.InnerException;
                Fail("unexpected exception", inner.ToString());
            }
        }
    }
}
