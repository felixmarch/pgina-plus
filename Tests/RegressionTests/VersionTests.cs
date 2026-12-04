using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;

namespace pGina.RegressionTests
{
    /// <summary>
    /// The product version must be the same everywhere (installer, .NET assemblies,
    /// native DLLs, CHANGELOG), and the product name must be "pGina Plus".
    /// </summary>
    static class VersionTests
    {
        const string ProductName = "pGina Plus";

        public static void Run(TestRunner t)
        {
            string nsi = File.ReadAllText(Program.RepoPath(@"Installer\nsis\pGinaInstaller.nsi"));
            string version = Match(nsi, "^!define VERSION \"([^\"]+)\"");
            string version4 = Match(nsi, "^!define VERSION4 \"([^\"]+)\"");
            t.Info("installer version: " + version);
            t.Check("installer VERSION is x.y.z", Regex.IsMatch(version ?? "", @"^\d+\.\d+\.\d+$"), "got " + version);
            t.Equal("installer VERSION4", version + ".0", version4);
            t.Equal("installer APPNAME", ProductName, Match(nsi, "^!define APPNAME \"([^\"]+)\""));

            // pGina.Core: ProductInfo and assembly attributes
            Assembly core = Program.LoadCore("pGina.Core.dll");
            Type info = core.GetType("pGina.Core.ProductInfo", true);
            Func<string, string> prop = name => (string)info.GetProperty(name).GetValue(null, null);
            t.Equal("ProductInfo.Name", ProductName, prop("Name"));
            t.Equal("ProductInfo.Version", version, prop("Version"));
            t.Equal("ProductInfo.PluginApiVersion", ApiCompatibilityTests.PluginApiVersion, prop("PluginApiVersion"));
            t.Equal("ProductInfo.FullName", ProductName + " " + version, prop("FullName"));

            foreach (string file in new[] { "pGina.Core.dll", "pGina.Shared.dll", "Abstractions.dll", "pGina.Service.ServiceHost.exe", "pGina.Configuration.exe" })
            {
                FileVersionInfo fvi = FileVersionInfo.GetVersionInfo(Path.Combine(Program.CoreBin, file));
                t.Equal(file + " product name", ProductName, fvi.ProductName);
                t.Equal(file + " product version", version, fvi.ProductVersion);
                t.Equal(file + " file version", version + ".0", fvi.FileVersion);
            }

            // native credential provider and GINA (VERSIONINFO in the .rc files)
            var native = new[]
            {
                Tuple.Create(@"x64\pGinaCredentialProvider.dll", PeFile.Amd64),
                Tuple.Create(@"Win32\pGinaCredentialProvider.dll", PeFile.I386),
            };
            foreach (var n in native)
            {
                string path = Path.Combine(Program.CoreBin, n.Item1);
                if (!File.Exists(path)) { t.Fail(n.Item1, "not built"); continue; }
                FileVersionInfo fvi = FileVersionInfo.GetVersionInfo(path);
                t.Equal(n.Item1 + " product name", ProductName, fvi.ProductName);
                t.Equal(n.Item1 + " product version", version, fvi.ProductVersion);
                t.Equal(n.Item1 + " file version", version + ".0", fvi.FileVersion);
                t.Equal(n.Item1 + " machine type", PeFile.MachineName(n.Item2), PeFile.MachineName(PeFile.Machine(path)));
            }

            // CHANGELOG has an entry for the current version
            string heading = ProductName + " " + version + " (";
            bool hasEntry = false;
            foreach (string line in File.ReadAllLines(Program.RepoPath("CHANGELOG.md")))
                if (line.StartsWith(heading)) { hasEntry = true; break; }
            t.Check("CHANGELOG.md has an entry \"" + heading + "...\"", hasEntry, "add the release to CHANGELOG.md");
        }

        static string Match(string text, string pattern)
        {
            Match m = Regex.Match(text, pattern, RegexOptions.Multiline);
            return m.Success ? m.Groups[1].Value : null;
        }
    }
}
