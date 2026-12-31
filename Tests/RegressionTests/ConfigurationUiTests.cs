using System;
using System.Linq;
using System.Windows.Forms;

namespace pGina.RegressionTests
{
    /// <summary>
    /// Logic of the configuration screens. No window is opened.
    /// </summary>
    static class ConfigurationUiTests
    {
        public static void Run(TestRunner t)
        {
            Type ui = Program.LoadCore("pGina.Configuration.exe").GetType("pGina.Configuration.ConfigurationUI", true);
            using (TabControl tabs = new TabControl())
            {
                TabPage sim = new TabPage("Simulation");
                tabs.TabPages.Add(new TabPage("General"));
                tabs.TabPages.Add(sim);
                tabs.TabPages.Add(new TabPage("Options"));
                Func<string> order = () => string.Join(",", tabs.TabPages.Cast<TabPage>().Select(p => p.Text).ToArray());

                R.Call(ui, "InsertTabBefore", tabs, sim, new TabPage("Advanced"));
                R.Call(ui, "InsertTabBefore", tabs, sim, new TabPage("Security"));
                t.Equal("tabs inserted before the window exists", "General,Advanced,Security,Simulation,Options", order());
                R.Call(ui, "InsertTabBefore", tabs, new TabPage("missing"), new TabPage("Last"));
                t.Equal("tab appended without an anchor", "General,Advanced,Security,Simulation,Options,Last", order());
                IntPtr handle = tabs.Handle;
                t.Equal("tabs kept when the window is created", "General,Advanced,Security,Simulation,Options,Last", order());
                R.Call(ui, "InsertTabBefore", tabs, sim, new TabPage("Later"));
                t.Equal("tab inserted after the window exists", "General,Advanced,Security,Later,Simulation,Options,Last", order());
            }

            Type ssh = R.Plugin("pGina.Plugin.SSHAuth.dll", "pGina.Plugin.SSHAuth.Configuration");
            Func<bool, string, string, bool, bool, string> v = (verify, fp, known, kbd, noPw) => R.Call<string>(ssh, "ValidateSettings", verify, fp, known, kbd, noPw);
            t.Equal("SSH defaults accepted", null, v(false, "", "", false, false));
            t.Check("SSH verification without key refused", v(true, " ", "", false, false) != null, "accepted");
            t.Equal("SSH verification with fingerprint", null, v(true, "SHA256:abc", "", false, false));
            t.Equal("SSH verification with known hosts", null, v(true, "", @"C:\known_hosts", false, false));
            t.Check("SSH without authentication method refused", v(false, "", "", false, true) != null, "accepted");
            t.Equal("SSH keyboard-interactive only", null, v(false, "", "", true, false));
        }
    }
}
