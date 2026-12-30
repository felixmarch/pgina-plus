using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace pGina.Plugin.SessionLimit
{
    /// <summary>
    /// Optional warning before a session reaches its time limit (pGina Plus 1.1.0).
    /// Each warning time is shown once per session.
    /// </summary>
    internal class LogoffWarning
    {
        public const string EnabledSetting = "WarnBeforeLogoff";
        public const string MinutesSetting = "WarningMinutes";
        public const string TitleSetting = "WarningTitle";
        public const string MessageSetting = "WarningMessage";

        public const string DefaultMinutes = "5,1";
        public const string DefaultTitle = "Session time limit";
        public const string DefaultMessage = "Your session will end in %m minute(s). Please save your work and log off.";

        // session -> smallest warning time already shown
        private readonly Dictionary<int, int> m_shown = new Dictionary<int, int>();

        public void Forget(int session)
        {
            lock (m_shown) m_shown.Remove(session);
        }

        /// <summary>
        /// Parses "10, 5, 1".  Returns null if an entry is invalid.
        /// </summary>
        public static int[] ParseMinutes(string text)
        {
            List<int> result = new List<int>();
            foreach (string part in (text ?? "").Split(new char[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int m;
                if (!int.TryParse(part, out m) || m < 1 || m > 1440)
                    return null;
                if (!result.Contains(m))
                    result.Add(m);
            }
            return result.OrderByDescending(m => m).ToArray();
        }

        /// <summary>
        /// Returns true if a warning is due now, with the remaining minutes to show.
        /// The timer runs once a minute, so a warning may come up to 30 seconds early.
        /// </summary>
        public bool IsDue(int session, TimeSpan remaining, int[] warnings, out int minutesLeft)
        {
            minutesLeft = 0;
            if (remaining <= TimeSpan.Zero || warnings == null)
                return false;

            int due = 0;
            foreach (int w in warnings)
                if (remaining.TotalSeconds <= w * 60 + 30 && (due == 0 || w < due))
                    due = w;
            if (due == 0)
                return false;

            lock (m_shown)
            {
                int shown;
                if (m_shown.TryGetValue(session, out shown) && shown <= due)
                    return false;
                m_shown[session] = due;
            }
            minutesLeft = Math.Max(1, (int)Math.Round(remaining.TotalMinutes, MidpointRounding.AwayFromZero));
            return true;
        }

        public static string Format(string message, int minutesLeft, int limit)
        {
            if (string.IsNullOrEmpty(message))
                message = DefaultMessage;
            return message.Replace("\\n", "\n").Replace("%m", minutesLeft.ToString()).Replace("%l", limit.ToString());
        }

        [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "WTSSendMessageW")]
        private static extern bool WTSSendMessage(IntPtr server, int session, string title, int titleLength,
            string message, int messageLength, int style, int timeout, out int response, bool wait);

        /// <summary>
        /// Shows a message box in the session without waiting for an answer.
        /// </summary>
        public static bool Show(int session, string title, string message, int timeoutSeconds)
        {
            const int MB_ICONWARNING = 0x30, MB_SETFOREGROUND = 0x10000, MB_TOPMOST = 0x40000;
            int response;
            return WTSSendMessage(IntPtr.Zero, session, title, title.Length * 2, message, message.Length * 2,
                MB_ICONWARNING | MB_SETFOREGROUND | MB_TOPMOST, timeoutSeconds, out response, false);
        }
    }
}
