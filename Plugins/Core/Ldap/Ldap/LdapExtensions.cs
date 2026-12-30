using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace pGina.Plugin.Ldap
{
    /// <summary>
    /// Helpers for the optional LDAP features of pGina Plus 1.1.0.  No registry or
    /// network access.
    /// </summary>
    internal static class LdapExtensions
    {
        public const string NestedGroupsSetting = "NestedAdGroups";
        public const string PasswordModifySetting = "UsePasswordModifyOperation";
        public const string EscapeSetting = "EscapeUsernames";
        public const string AdMessagesSetting = "DetailedAdErrors";

        public const string PasswordModifyOid = "1.3.6.1.4.1.4203.1.11.1";
        public const string InChainOid = "1.2.840.113556.1.4.1941";

        /// <summary>
        /// Escapes a value for an LDAP search filter (RFC 4515).
        /// </summary>
        public static string EscapeFilterValue(string value)
        {
            if (value == null) return "";
            StringBuilder sb = new StringBuilder();
            foreach (char c in value)
            {
                switch (c)
                {
                    case '\\': sb.Append(@"\5c"); break;
                    case '*': sb.Append(@"\2a"); break;
                    case '(': sb.Append(@"\28"); break;
                    case ')': sb.Append(@"\29"); break;
                    case '\0': sb.Append(@"\00"); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }

        /// <summary>
        /// Escapes a value for a distinguished name (RFC 4514).
        /// </summary>
        public static string EscapeDnValue(string value)
        {
            if (value == null) return "";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c == '\0')
                    sb.Append(@"\00");
                else if (",+\"\\<>;=".IndexOf(c) >= 0 || (i == 0 && (c == '#' || c == ' ')) || (i == value.Length - 1 && c == ' '))
                    sb.Append('\\').Append(c);
                else
                    sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>
        /// true if the pattern is a DN ("uid=%u,dc=example,dc=com") and not a plain
        /// bind name ("%u", "%u@example.com", "EXAMPLE\%u").
        /// </summary>
        public static bool IsDnPattern(string pattern)
        {
            return pattern != null && pattern.IndexOf('=') >= 0;
        }

        public static string FillDnPattern(string pattern, string username)
        {
            return pattern.Replace("%u", IsDnPattern(pattern) ? EscapeDnValue(username) : username);
        }

        public static string FillSearchFilter(string filter, string username)
        {
            return filter.Replace("%u", EscapeFilterValue(username));
        }

        /// <summary>
        /// Filter that matches if the user is a direct or nested member of the group
        /// (LDAP_MATCHING_RULE_IN_CHAIN of Active Directory).
        /// </summary>
        public static string NestedMemberFilter(string userDn)
        {
            return string.Format("(member:{0}:={1})", InChainOid, EscapeFilterValue(userDn));
        }

        /// <summary>
        /// Filter to find the Active Directory object of a plain bind name.
        /// </summary>
        public static string BindNameFilter(string bindName)
        {
            string name = bindName ?? "";
            int slash = name.IndexOf('\\');
            if (slash >= 0)
                return string.Format("(sAMAccountName={0})", EscapeFilterValue(name.Substring(slash + 1)));
            if (name.IndexOf('@') > 0)
                return string.Format("(|(userPrincipalName={0})(sAMAccountName={1}))", EscapeFilterValue(name), EscapeFilterValue(name.Substring(0, name.IndexOf('@'))));
            return string.Format("(sAMAccountName={0})", EscapeFilterValue(name));
        }

        /// <summary>
        /// The "dc=..." part of a DN, or null.
        /// </summary>
        public static string DomainOf(string dn)
        {
            Match m = Regex.Match(dn ?? "", @"(?:^|(?<!\\),)\s*(dc\s*=.*)$", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.Trim() : null;
        }

        /// <summary>
        /// BER encoding of the PasswdModifyRequestValue of RFC 3062.  Null fields are left out.
        /// </summary>
        public static byte[] EncodePasswordModify(string identity, string oldPassword, string newPassword)
        {
            MemoryStream body = new MemoryStream();
            WriteField(body, 0x80, identity);
            WriteField(body, 0x81, oldPassword);
            WriteField(body, 0x82, newPassword);
            MemoryStream result = new MemoryStream();
            WriteTlv(result, 0x30, body.ToArray());
            return result.ToArray();
        }

        private static void WriteField(Stream s, byte tag, string value)
        {
            if (value != null)
                WriteTlv(s, tag, Encoding.UTF8.GetBytes(value));
        }

        private static void WriteTlv(Stream s, byte tag, byte[] value)
        {
            s.WriteByte(tag);
            int n = value.Length;
            if (n < 0x80)
                s.WriteByte((byte)n);
            else
            {
                List<byte> len = new List<byte>();
                for (; n > 0; n >>= 8) len.Insert(0, (byte)n);
                s.WriteByte((byte)(0x80 | len.Count));
                s.Write(len.ToArray(), 0, len.Count);
            }
            s.Write(value, 0, value.Length);
        }

        /// <summary>
        /// Explains the sub-code in an Active Directory bind error such as
        /// "80090308: LdapErr: DSID-0C09042F, comment: AcceptSecurityContext error, data 775, v4563".
        /// Returns null for wrong credentials and unknown errors.
        /// </summary>
        public static string DescribeAdError(string serverError)
        {
            if (string.IsNullOrEmpty(serverError))
                return null;
            Match m = Regex.Match(serverError, @"\bdata\s+([0-9a-fA-F]+)\b");
            if (!m.Success)
                return null;
            switch (m.Groups[1].Value.ToLowerInvariant())
            {
                case "530": return "You are not allowed to log on at this time.";
                case "531": return "You are not allowed to log on to this computer.";
                case "532": return "Your password has expired. Please change your password or contact your administrator.";
                case "533": return "Your account has been disabled. Please contact your administrator.";
                case "701": return "Your account has expired. Please contact your administrator.";
                case "773": return "You must change your password before you can log on.";
                case "775": return "Your account is locked. Please try again later or contact your administrator.";
                default: return null;
            }
        }

        /// <summary>
        /// 81 = server down, 85 = timeout, 91 = connect error.
        /// </summary>
        public static bool IsUnavailableCode(int code)
        {
            return code == 81 || code == 85 || code == 91;
        }
    }
}
