using System;

namespace pGina.Plugin.MySqlLogger
{
    /// <summary>
    /// Optional SQL for the session log that marks open sessions with NULL instead of
    /// the zero date, which MySQL rejects in its default strict mode (setting "UseNullForOpenSessions").
    /// </summary>
    internal static class SessionSql
    {
        public const string Setting = "UseNullForOpenSessions";

        // Also matches zero dates written before the option was enabled.  Comparing the
        // text avoids the error that strict mode raises for a comparison with 0.
        private const string Open = "(logoutstamp IS NULL OR CAST(logoutstamp AS CHAR(32)) LIKE '0000-00-00%')";

        public static string CloseOpenSessions(string table)
        {
            return string.Format("UPDATE {0} SET logoutstamp=NOW() WHERE {1} AND machine=@machine AND ipaddress=@ipaddress", table, Open);
        }

        public static string InsertSession(string table)
        {
            return string.Format("INSERT INTO {0} (dbid, loginstamp, logoutstamp, username, machine, ipaddress) " +
                "VALUES (NULL, NOW(), NULL, @username, @machine, @ipaddress)", table);
        }

        public static string CloseUserSession(string table)
        {
            return string.Format("UPDATE {0} SET logoutstamp=NOW() WHERE {1} AND username=@username AND machine=@machine AND ipaddress=@ipaddress", table, Open);
        }

        public static string ShowColumn(string table)
        {
            return string.Format("SHOW COLUMNS FROM {0} LIKE 'logoutstamp'", table);
        }

        public static string AllowNull(string table)
        {
            return string.Format("ALTER TABLE {0} MODIFY logoutstamp DATETIME NULL", table);
        }

        /// <summary>
        /// sql_mode without the checks that would stop ALTER TABLE on rows with zero dates.
        /// </summary>
        public static string RelaxedSqlMode(string mode)
        {
            System.Collections.Generic.List<string> keep = new System.Collections.Generic.List<string>();
            foreach (string m in (mode ?? "").Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string u = m.Trim().ToUpperInvariant();
                if (u == "NO_ZERO_DATE" || u == "NO_ZERO_IN_DATE" || u == "STRICT_TRANS_TABLES" || u == "STRICT_ALL_TABLES" ||
                    u == "TRADITIONAL" || u == "ALLOW_INVALID_DATES")
                    continue;
                keep.Add(m.Trim());
            }
            return string.Join(",", keep.ToArray());
        }
    }
}
