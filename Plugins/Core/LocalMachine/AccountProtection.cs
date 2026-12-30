using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace pGina.Plugin.LocalMachine
{
    internal enum ProtectionDecision
    {
        /// <summary>Create or update the account as usual.</summary>
        Sync,
        /// <summary>The user proved to know the local password: log on, but leave the account unchanged.</summary>
        LeaveUnchanged,
        /// <summary>Refuse the logon.</summary>
        Deny
    }

    /// <summary>
    /// Optional protection of existing local accounts (pGina Plus 1.1.0).
    /// This class holds the rules only; it doesn't access the registry or the SAM.
    /// </summary>
    internal static class AccountProtection
    {
        public const string ProtectExistingSetting = "ProtectExistingAccounts";
        public const string ProtectedAccountsSetting = "ProtectedAccounts";
        public const string AllowedAccountsSetting = "AllowedExistingAccounts";
        public const string KeepPasswordSetting = "KeepUnchangedPassword";
        public const string SecureRandomSetting = "SecureRandomPasswords";
        /// <summary>SIDs of the accounts pGina created or adopted while the protection was on.</summary>
        public const string ManagedAccountsSetting = "ManagedAccounts";

        public const string Marker = "pGina created";

        /// <param name="exists">the local account exists</param>
        /// <param name="isProtected">the account is on the list of protected accounts</param>
        /// <param name="protectExisting">the takeover protection is on</param>
        /// <param name="managed">the account was created by pGina or is allowed explicitly</param>
        /// <param name="knowsLocalPassword">checks whether the password is the current local password</param>
        public static ProtectionDecision Decide(bool exists, bool isProtected, bool protectExisting, bool managed, Func<bool> knowsLocalPassword)
        {
            if (isProtected)
                return exists && knowsLocalPassword() ? ProtectionDecision.LeaveUnchanged : ProtectionDecision.Deny;
            if (!protectExisting || !exists || managed)
                return ProtectionDecision.Sync;
            return knowsLocalPassword() ? ProtectionDecision.LeaveUnchanged : ProtectionDecision.Deny;
        }

        /// <summary>
        /// true if the account is named in the list.  Entries are account names
        /// (case-insensitive, * and ? allowed) or SIDs.  "Administrator" and "Guest" also
        /// match the built-in accounts if they were renamed or have a localized name.
        /// </summary>
        public static bool IsListed(IEnumerable<string> list, string username, string sid)
        {
            if (list == null)
                return false;
            string name = (username ?? "").Trim();
            foreach (string raw in list)
            {
                string entry = (raw ?? "").Trim();
                if (entry.Length == 0)
                    continue;
                int slash = entry.LastIndexOf('\\');
                if (slash >= 0)
                    entry = entry.Substring(slash + 1);

                if (sid != null)
                {
                    if (string.Equals(entry, sid, StringComparison.OrdinalIgnoreCase))
                        return true;
                    if (sid.StartsWith("S-1-5-21-", StringComparison.OrdinalIgnoreCase))
                    {
                        if (string.Equals(entry, "Administrator", StringComparison.OrdinalIgnoreCase) && sid.EndsWith("-500"))
                            return true;
                        if (string.Equals(entry, "Guest", StringComparison.OrdinalIgnoreCase) && sid.EndsWith("-501"))
                            return true;
                    }
                }
                if (Matches(entry, name))
                    return true;
            }
            return false;
        }

        private static bool Matches(string pattern, string name)
        {
            if (pattern.IndexOfAny(new char[] { '*', '?' }) < 0)
                return string.Equals(pattern, name, StringComparison.OrdinalIgnoreCase);
            string regex = "^" + System.Text.RegularExpressions.Regex.Escape(pattern).Replace(@"\*", ".*").Replace(@"\?", ".") + "$";
            return System.Text.RegularExpressions.Regex.IsMatch(name, regex, System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        }

        /// <summary>
        /// Keeps the "pGina created" marker when a plugin supplies a new description.
        /// </summary>
        public static string KeepMarker(string description)
        {
            if (string.IsNullOrEmpty(description) || description.Contains(Marker))
                return description;
            return string.Format("{0} ({1})", description, Marker);
        }

        /// <summary>
        /// Random password from a cryptographic generator, with at least two characters of
        /// each class (upper case, lower case, digits, symbols).
        /// </summary>
        public static string GenerateSecurePassword(int length)
        {
            if (length < 8)
                throw new ArgumentException("length must be at least 8.");
            string[] classes = { "ABCDEFGHIJKLMNOPQRSTUVWXYZ", "abcdefghijklmnopqrstuvwxyz", "0123456789", "!#$%&*+-=?@_" };
            string all = string.Concat(classes);
            char[] pass = new char[length];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create())
            {
                int i = 0;
                foreach (string c in classes)
                {
                    pass[i++] = c[Next(rng, c.Length)];
                    pass[i++] = c[Next(rng, c.Length)];
                }
                for (; i < length; i++)
                    pass[i] = all[Next(rng, all.Length)];
                for (i = length - 1; i > 0; i--)
                {
                    int j = Next(rng, i + 1);
                    char t = pass[i]; pass[i] = pass[j]; pass[j] = t;
                }
            }
            return new string(pass);
        }

        /// <summary>Uniform random number in [0, max).</summary>
        private static int Next(RandomNumberGenerator rng, int max)
        {
            byte[] b = new byte[4];
            uint limit = uint.MaxValue - (uint.MaxValue % (uint)max);
            uint v;
            do
            {
                rng.GetBytes(b);
                v = BitConverter.ToUInt32(b, 0);
            } while (v >= limit);
            return (int)(v % (uint)max);
        }
    }
}
