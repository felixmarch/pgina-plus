using System;
using System.Diagnostics;
using System.IO;

using log4net;

namespace pGina.Core
{
    /// <summary>
    /// Optional automatic restart of the pGina service after a crash (global settings
    /// "ServiceAutoRestart" and "ServiceAutoRestartDelaySeconds").  Uses the recovery
    /// actions of the Windows service control manager.
    /// </summary>
    public static class ServiceRecovery
    {
        private const string ServiceName = "pGina";
        private static readonly ILog m_logger = LogManager.GetLogger("ServiceRecovery");

        public static bool Enabled
        {
            get { return Settings.GetBool("ServiceAutoRestart", false); }
        }

        /// <summary>
        /// Configures the recovery actions if the feature is enabled.  Does nothing if it
        /// is disabled, so recovery actions set by hand are kept.  Never throws.
        /// </summary>
        public static void ApplyIfEnabled()
        {
            if (Enabled)
                Configure(true);
        }

        /// <summary>
        /// Sets or removes the recovery actions of the pGina service.  Never throws.
        /// </summary>
        public static bool Configure(bool enable)
        {
            try
            {
                int delay = Math.Max(1, Math.Min(3600, Settings.GetInt("ServiceAutoRestartDelaySeconds", 10)));
                string output;
                bool ok = RunSc(BuildArguments(enable, delay), out output);
                if (ok)
                    m_logger.InfoFormat("Automatic restart of the service after a crash {0}.", enable ? "enabled" : "disabled");
                else
                    m_logger.ErrorFormat("Unable to configure the automatic restart of the service: {0}", output.Trim());
                return ok;
            }
            catch (Exception e)
            {
                m_logger.ErrorFormat("Unable to configure the automatic restart of the service: {0}", e.Message);
                return false;
            }
        }

        internal static string BuildArguments(bool enable, int delaySeconds)
        {
            if (!enable)
                return string.Format("failure {0} reset= 0 actions= \"\"", ServiceName);
            int ms = delaySeconds * 1000;
            // the failure counter is reset after one day without a crash
            return string.Format("failure {0} reset= 86400 actions= restart/{1}/restart/{1}/restart/{2}", ServiceName, ms, ms * 6);
        }

        private static bool RunSc(string arguments, out string output)
        {
            ProcessStartInfo info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sc.exe"), arguments);
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardOutput = true;
            using (Process p = Process.Start(info))
            {
                output = p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                return p.ExitCode == 0;
            }
        }
    }
}
