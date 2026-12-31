using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Principal;

namespace pGina.IntegrationTests
{
    static class Program
    {
        public static string Root, Installer, PreviousInstaller, OutputDir, WorkDir, Only;

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "host") return ServiceHost.RunChild();
            if (args.Length == 3 && args[0] == "watch") return RemoteDesktopTests.Watch(args[1], args[2]);

            string suite = args.Length > 0 ? args[0] : "";
            bool force = false;
            for (int i = 1; i < args.Length; i++)
            {
                if (args[i] == "--force") force = true;
                else if (i + 1 >= args.Length) return Usage();
                else if (args[i] == "--installer") Installer = Path.GetFullPath(args[++i]);
                else if (args[i] == "--previous") PreviousInstaller = Path.GetFullPath(args[++i]);
                else if (args[i] == "--output") OutputDir = Path.GetFullPath(args[++i]);
                else if (args[i] == "--only") Only = args[++i];
                else return Usage();
            }
            if (suite != "service" && suite != "servers" && suite != "rdp") return Usage();

            if (!TestRunner.InGitHub && !force)
            {
                Console.Error.WriteLine("These tests install pGina Plus and create local accounts. Run them only on a disposable VM, with --force.");
                return 2;
            }
            if (!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
            {
                Console.Error.WriteLine("Run as administrator.");
                return 2;
            }
            if (PGina.ServiceExists())
            {
                Console.Error.WriteLine("pGina is already installed on this computer.");
                return 2;
            }

            Root = FindRoot();
            if (Installer == null && Root != null)
                Installer = Directory.GetFiles(Path.Combine(Root, @"Installer\nsis"), "pGinaPlus-*-setup.exe")
                    .OrderBy(File.GetLastWriteTimeUtc).LastOrDefault();
            if (Installer == null || !File.Exists(Installer))
            {
                Console.Error.WriteLine("Installer not found, use --installer.");
                return 2;
            }
            WorkDir = Path.Combine(Path.GetTempPath(), "pgina-it-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(WorkDir);
            if (OutputDir == null) OutputDir = Path.Combine(Path.GetTempPath(), "pgina-it-output");
            Directory.CreateDirectory(OutputDir);

            Console.WriteLine("pGina Plus integration tests: " + suite);
            Console.WriteLine("Installer: " + Installer);
            TestRunner t = new TestRunner();
            Machine.RemoveTestAccounts();
            try
            {
                if (suite == "service") ServiceTests.Run(t);
                else if (suite == "servers") ServerTests.Run(t);
                else RemoteDesktopTests.Run(t);
            }
            catch (Exception e)
            {
                t.Fail("unexpected exception", e.ToString());
            }
            finally
            {
                try { PGina.Uninstall(); } catch (Exception e) { Console.WriteLine("Uninstall failed: " + e.Message); }
                Machine.RemoveTestAccounts();
                try { Directory.Delete(WorkDir, true); } catch (Exception) { }
            }

            Console.WriteLine();
            if (t.Failures.Count == 0)
                Console.WriteLine("All {0} checks passed.", t.Checks);
            else
            {
                Console.WriteLine("{0} of {1} checks FAILED:", t.Failures.Count, t.Checks);
                foreach (string f in t.Failures) Console.WriteLine("  " + f);
            }
            // don't wait for leftover threads
            Environment.Exit(t.Failures.Count == 0 ? 0 : 1);
            return 0;
        }

        private static int Usage()
        {
            Console.Error.WriteLine("Usage: pGina.IntegrationTests.exe service|servers|rdp [--installer <setup.exe>] [--previous <setup.exe>]");
            Console.Error.WriteLine("       [--output <folder for logs>] [--only <server>] [--force]");
            return 2;
        }

        private static string FindRoot()
        {
            foreach (string start in new[] { Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), Directory.GetCurrentDirectory() })
                for (string dir = start; dir != null; dir = Path.GetDirectoryName(dir))
                    if (File.Exists(Path.Combine(dir, "pGinaBuild.msbuild.xml"))) return dir;
            return null;
        }

        public static string WorkFile(string name, string content)
        {
            string path = Path.Combine(WorkDir, name);
            File.WriteAllText(path, content);
            return path;
        }
    }
}
