using System;
using System.IO;
using System.Reflection;

namespace pGina.RegressionTests
{
    /// <summary>
    /// pGina Plus regression tests.
    ///
    ///   pGina.RegressionTests.exe [--root &lt;repository&gt;] [--update-api-baseline]
    ///
    /// Run after building (msbuild pGinaBuild.msbuild.xml /t:Test does both). Tests the
    /// binaries in pGina\src\bin, Plugins\Core\bin and Plugins\Contrib\bin. The tests
    /// only read files; they don't touch the registry or install anything.
    /// Exit code: number of failed checks (0 = all passed).
    /// </summary>
    static class Program
    {
        public static string Root;
        public static string CoreBin;
        public static string[] PluginBins;

        static int Main(string[] args)
        {
            bool updateBaseline = false;
            bool lateTls = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--update-api-baseline") updateBaseline = true;
                else if (args[i] == "--late-tls") lateTls = true;
                else if (args[i] == "--root" && i + 1 < args.Length) Root = Path.GetFullPath(args[++i]);
                else
                {
                    Console.Error.WriteLine("Usage: pGina.RegressionTests.exe [--root <repository>] [--update-api-baseline]");
                    return 1;
                }
            }

            if (Root == null) Root = FindRoot();
            if (Root == null)
            {
                Console.Error.WriteLine("Repository root (with pGinaBuild.msbuild.xml) not found, use --root");
                return 1;
            }
            CoreBin = Path.Combine(Root, @"pGina\src\bin");
            PluginBins = new[] { Path.Combine(Root, @"Plugins\Core\bin"), Path.Combine(Root, @"Plugins\Contrib\bin") };

            // The tested assemblies are not copied next to this program: resolve them
            // from the build output, like the pGina service does.
            AppDomain.CurrentDomain.AssemblyResolve += ResolveAssembly;

            if (lateTls)
            {
                TestRunner child = new TestRunner();
                child.Run("TLS policy (applied late)", r => CoreFeatureTests.CheckTls(r, true));
                return child.Failures.Count;
            }

            Console.WriteLine("pGina Plus regression tests");
            Console.WriteLine("Repository: " + Root);

            TestRunner t = new TestRunner();
            t.Run("Plugin API compatibility", r => ApiCompatibilityTests.Run(r, updateBaseline));
            t.Run("Plugins load", PluginLoadTests.Run);
            t.Run("LDAP password hashes", LdapTests.RunHashes);
            t.Run("LDAP certificate host name check", LdapTests.RunCertificateHostCheck);
            t.Run("Versions", VersionTests.Run);
            t.Run("Optional features are off by default", CoreFeatureTests.RunDefaults);
            t.Run("Cryptographic helpers", CoreFeatureTests.RunCrypto);
            t.Run("TLS policy", CoreFeatureTests.RunTls);
            t.Run("Log rotation and service recovery", CoreFeatureTests.RunOperations);
            t.Run("Offline logon", CoreFeatureTests.RunOffline);
            t.Run("Audit events", CoreFeatureTests.RunAudit);
            t.Run("Configuration export and import", CoreFeatureTests.RunTransfer);
            t.Run("Health check", CoreFeatureTests.RunHealth);
            t.Run("Server availability reporting", PluginFeatureTests.RunAvailability);
            t.Run("Local account protection", PluginFeatureTests.RunLocalMachine);
            t.Run("Session Limit warning", PluginFeatureTests.RunSessionLimit);
            t.Run("RADIUS Message-Authenticator and groups", PluginFeatureTests.RunRadius);
            t.Run("Optional LDAP features", PluginFeatureTests.RunLdap);
            t.Run("Optional MySQL features", PluginFeatureTests.RunMySql);
            t.Run("Configuration screens", ConfigurationUiTests.Run);

            Console.WriteLine();
            if (t.Failures.Count == 0)
            {
                Console.WriteLine("All {0} checks passed.", t.Checks);
                return 0;
            }
            Console.WriteLine("{0} of {1} checks FAILED:", t.Failures.Count, t.Checks);
            foreach (string f in t.Failures)
                Console.WriteLine("  " + f);
            return t.Failures.Count;
        }

        private static string FindRoot()
        {
            string dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir, "pGinaBuild.msbuild.xml"))) return dir;
                dir = Path.GetDirectoryName(dir);
            }
            dir = Directory.GetCurrentDirectory();
            return File.Exists(Path.Combine(dir, "pGinaBuild.msbuild.xml")) ? dir : null;
        }

        private static Assembly ResolveAssembly(object sender, ResolveEventArgs e)
        {
            string file = new AssemblyName(e.Name).Name + ".dll";
            string path = Path.Combine(CoreBin, file);
            if (File.Exists(path)) return Assembly.LoadFrom(path);
            foreach (string dir in PluginBins)
            {
                path = Path.Combine(dir, file);
                if (File.Exists(path)) return Assembly.LoadFrom(path);
            }
            return null;
        }

        /// <summary>Loads an assembly of the core (pGina\src\bin).</summary>
        public static Assembly LoadCore(string file)
        {
            return Assembly.LoadFrom(Path.Combine(CoreBin, file));
        }

        /// <summary>Loads a plugin assembly from Plugins\Core\bin or Plugins\Contrib\bin.</summary>
        public static Assembly LoadPlugin(string file)
        {
            // pGina.Shared and Abstractions must come from the core first, as in the service
            LoadCore("pGina.Shared.dll");
            foreach (string dir in PluginBins)
            {
                string path = Path.Combine(dir, file);
                if (File.Exists(path)) return Assembly.LoadFrom(path);
            }
            throw new FileNotFoundException("Plugin not built: " + file);
        }

        public static string RepoPath(string relative)
        {
            return Path.Combine(Root, relative);
        }
    }
}
