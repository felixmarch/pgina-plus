using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;

using log4net;

using pGina.Shared.Interfaces;
using pGina.Shared.Types;

namespace pGina.Core
{
    /// <summary>
    /// Records which plugin decided a logon, for the audit event.
    /// </summary>
    internal class AuditTrace
    {
        public string Stage = "Authentication";
        public List<string> Accepted = new List<string>();
        public List<string> Rejected = new List<string>();
        public string Decider;

        public void Authentication(IPluginBase plugin, bool success)
        {
            (success ? Accepted : Rejected).Add(Describe(plugin));
        }

        public void Step(string stage, IPluginBase plugin, bool success)
        {
            Stage = stage;
            if (!success)
                Decider = Describe(plugin);
        }

        public static string Describe(IPluginBase plugin)
        {
            string name;
            try { name = plugin.Name; }
            catch { name = "?"; }
            return string.Format("{0} ({1})", name, plugin.Uuid);
        }
    }

    /// <summary>
    /// Optional audit events in the Windows Application event log, source "pGinaAudit"
    /// (global setting "AuditEvents").  Writing an event never fails a logon.
    /// </summary>
    public static class AuditLog
    {
        public const string Source = "pGinaAudit";

        public const int LogonSucceeded = 4100;
        public const int LogonFailed = 4101;
        public const int OfflineLogonSucceeded = 4102;
        public const int PasswordChanged = 4110;
        public const int PasswordChangeFailed = 4111;

        private static readonly ILog m_logger = LogManager.GetLogger("AuditLog");
        private static readonly object m_lock = new object();
        private static bool m_sourceReady = false;

        // replaced by tests
        internal static Action<int, EventLogEntryType, string> Writer = WriteToEventLog;

        public static bool Enabled
        {
            get { return Settings.GetBool("AuditEvents", false); }
        }

        /// <summary>
        /// Writes the result of a logon processed by the plugins.
        /// </summary>
        public static void Logon(PluginDriver driver, string enteredUsername, BooleanResult result)
        {
            if (!Enabled)
                return;
            try
            {
                UserInformation user = driver.UserInformation;
                AuditTrace trace = driver.AuditTrace ?? new AuditTrace();
                bool offline = ServerAvailability.IsOfflineLogon(driver.SessionProperties);
                string reason = driver.LogonInformation.Reason;

                int id = !result.Success ? LogonFailed : offline ? OfflineLogonSucceeded : LogonSucceeded;
                string title = !result.Success ? "pGina logon failed." :
                    offline ? "pGina logon succeeded with cached credentials (offline logon)." : "pGina logon succeeded.";

                string stage, decider;
                if (result.Success)
                {
                    stage = "Authentication";
                    decider = string.Join(", ", trace.Accepted.ToArray());
                }
                else if (trace.Decider != null)
                {
                    stage = trace.Stage;
                    decider = trace.Decider;
                }
                else
                {
                    stage = trace.Stage;
                    decider = trace.Rejected.Count > 0 ? string.Join(", ", trace.Rejected.ToArray()) : "(none)";
                }

                StringBuilder sb = new StringBuilder();
                sb.AppendLine(title).AppendLine();
                Field(sb, "User name", enteredUsername);
                Field(sb, "Account", result.Success ? Account(user.Domain, user.Username) : "-");
                Field(sb, "Type", reason);
                Field(sb, "Session", user.SessionID.ToString());
                Field(sb, "Stage", stage);
                Field(sb, "Decided by", decider);
                if (result.Success)
                    Field(sb, "Groups", string.Join(", ", user.Groups.Where(g => g != null).Select(g => g.Name).ToArray()));
                else
                {
                    if (offline) Field(sb, "Offline logon", "yes");
                    Field(sb, "Message", FirstLine(result.Message));
                }
                Write(id, result.Success ? EventLogEntryType.Information : EventLogEntryType.Warning, sb.ToString());
            }
            catch (Exception e)
            {
                m_logger.ErrorFormat("Unable to write audit event: {0}", e.Message);
            }
        }

        /// <summary>
        /// Writes the result of a logon that was decided without the plugins.
        /// </summary>
        public static void DirectLogon(string enteredUsername, bool success, string domain, string username,
            string reason, int session, string decidedBy, string message)
        {
            if (!Enabled)
                return;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(success ? "pGina logon succeeded." : "pGina logon failed.").AppendLine();
            Field(sb, "User name", enteredUsername);
            Field(sb, "Account", success ? Account(domain, username) : "-");
            Field(sb, "Type", reason);
            Field(sb, "Session", session.ToString());
            Field(sb, "Stage", "Authentication");
            Field(sb, "Decided by", decidedBy);
            if (!success)
                Field(sb, "Message", FirstLine(message));
            Write(success ? LogonSucceeded : LogonFailed, success ? EventLogEntryType.Information : EventLogEntryType.Warning, sb.ToString());
        }

        /// <summary>
        /// Writes the result of a password change.
        /// </summary>
        public static void PasswordChange(string username, string domain, bool success, IEnumerable<IPluginBase> decidedBy, string message)
        {
            if (!Enabled)
                return;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(success ? "pGina password change succeeded." : "pGina password change failed.").AppendLine();
            Field(sb, "User name", username);
            Field(sb, "Domain", string.IsNullOrEmpty(domain) ? "-" : domain);
            string decider = decidedBy == null ? "" : string.Join(", ", decidedBy.Select(AuditTrace.Describe).ToArray());
            Field(sb, "Decided by", decider.Length == 0 ? "(none)" : decider);
            if (!success)
                Field(sb, "Message", FirstLine(message));
            Write(success ? PasswordChanged : PasswordChangeFailed, success ? EventLogEntryType.Information : EventLogEntryType.Warning, sb.ToString());
        }

        private static string Account(string domain, string username)
        {
            return (string.IsNullOrEmpty(domain) ? Environment.MachineName : domain) + "\\" + username;
        }

        private static void Field(StringBuilder sb, string name, string value)
        {
            sb.Append(name).Append(": ").AppendLine(Clean(value));
        }

        private static string FirstLine(string text)
        {
            if (text == null) return "";
            return text.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        }

        /// <summary>
        /// Keeps user input from forging additional lines in an event.
        /// </summary>
        internal static string Clean(string value)
        {
            if (value == null) return "";
            StringBuilder sb = new StringBuilder();
            foreach (char c in value.Length > 1000 ? value.Substring(0, 1000) + "..." : value)
                sb.Append(char.IsControl(c) || c == '\u2028' || c == '\u2029' ? ' ' : c);
            return sb.ToString();
        }

        private static void Write(int id, EventLogEntryType type, string text)
        {
            try
            {
                Writer(id, type, text);
            }
            catch (Exception e)
            {
                m_logger.ErrorFormat("Unable to write audit event: {0}", e.Message);
            }
        }

        private static void WriteToEventLog(int id, EventLogEntryType type, string text)
        {
            lock (m_lock)
            {
                if (!m_sourceReady)
                {
                    if (!EventLog.SourceExists(Source))
                        EventLog.CreateEventSource(Source, "Application");
                    m_sourceReady = true;
                }
            }
            EventLog.WriteEntry(Source, text, type, id);
        }
    }
}
