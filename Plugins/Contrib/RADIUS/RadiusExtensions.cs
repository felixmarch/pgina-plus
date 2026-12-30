using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace pGina.Plugin.RADIUS
{
    /// <summary>
    /// Optional features of pGina Plus 1.1.0 that work on the raw bytes of RADIUS packets:
    /// the Message-Authenticator attribute (RFC 3579, protection against BlastRADIUS /
    /// CVE-2024-3596) and the mapping of reply attributes to local groups.
    /// </summary>
    internal static class MessageAuthenticator
    {
        public const string ModeSetting = "MessageAuthenticator";
        public const string ModeOff = "Off";
        public const string ModeSend = "Send";
        public const string ModeRequire = "Require";

        private const byte AttributeType = 80;

        public enum Check { Missing, Valid, Invalid }

        public static string NormalizeMode(string mode)
        {
            if (string.Equals(mode, ModeSend, StringComparison.OrdinalIgnoreCase)) return ModeSend;
            if (string.Equals(mode, ModeRequire, StringComparison.OrdinalIgnoreCase)) return ModeRequire;
            return ModeOff;
        }

        /// <summary>
        /// Returns a copy of the Access-Request with a Message-Authenticator as first attribute.
        /// </summary>
        public static byte[] Sign(byte[] request, string secret)
        {
            byte[] result = new byte[request.Length + 18];
            Buffer.BlockCopy(request, 0, result, 0, 20);
            result[2] = (byte)(result.Length >> 8);
            result[3] = (byte)result.Length;
            result[20] = AttributeType;
            result[21] = 18;
            Buffer.BlockCopy(request, 20, result, 38, request.Length - 20);
            Buffer.BlockCopy(Hmac(result, secret), 0, result, 22, 16);
            return result;
        }

        /// <summary>
        /// Checks the Message-Authenticator of a response.
        /// </summary>
        public static Check Verify(byte[] response, byte[] requestAuthenticator, string secret)
        {
            List<RawAttribute> attributes = RawAttribute.Parse(response);
            if (attributes == null)
                return Check.Invalid;
            List<RawAttribute> found = attributes.Where(a => a.Type == AttributeType).ToList();
            if (found.Count == 0)
                return Check.Missing;
            if (found.Count > 1 || found[0].Value.Length != 16)
                return Check.Invalid;

            byte[] copy = new byte[(response[2] << 8) | response[3]];
            Buffer.BlockCopy(response, 0, copy, 0, copy.Length);
            Buffer.BlockCopy(requestAuthenticator, 0, copy, 4, 16);
            Array.Clear(copy, found[0].Offset, 16);
            byte[] expected = Hmac(copy, secret);

            int diff = 0;
            for (int i = 0; i < 16; i++)
                diff |= expected[i] ^ found[0].Value[i];
            return diff == 0 ? Check.Valid : Check.Invalid;
        }

        private static byte[] Hmac(byte[] data, string secret)
        {
            using (HMACMD5 hmac = new HMACMD5(Encoding.UTF8.GetBytes(secret ?? "")))
                return hmac.ComputeHash(data);
        }
    }

    internal class RawAttribute
    {
        public int Type;
        public int Offset;
        public byte[] Value;

        /// <summary>
        /// Parses the attributes of a packet; null if the packet is malformed.
        /// </summary>
        public static List<RawAttribute> Parse(byte[] packet)
        {
            if (packet == null || packet.Length < 20)
                return null;
            int length = (packet[2] << 8) | packet[3];
            if (length < 20 || length > packet.Length)
                return null;
            return ParseList(packet, 20, length);
        }

        public static List<RawAttribute> ParseList(byte[] data, int start, int end)
        {
            List<RawAttribute> list = new List<RawAttribute>();
            for (int i = start; i < end; )
            {
                if (i + 1 >= end)
                    return null;
                int len = data[i + 1];
                if (len < 2 || i + len > end)
                    return null;
                byte[] value = new byte[len - 2];
                Buffer.BlockCopy(data, i + 2, value, 0, value.Length);
                list.Add(new RawAttribute { Type = data[i], Offset = i + 2, Value = value });
                i += len;
            }
            return list;
        }

        public static uint ToUInt(byte[] v, int o)
        {
            return ((uint)v[o] << 24) | ((uint)v[o + 1] << 16) | ((uint)v[o + 2] << 8) | v[o + 3];
        }
    }

    /// <summary>
    /// Rule "attribute=pattern -> group[, group]".
    /// attribute: a name (Filter-Id, Class, ...), a number, or vendor:id:type.
    /// pattern: text with * and ?, case-insensitive.  %v in a group is the attribute value.
    /// </summary>
    internal class GroupMapping
    {
        public const string EnabledSetting = "GroupMapping";
        public const string RulesSetting = "GroupMappingRules";

        private static readonly Dictionary<string, int> Names = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            { "User-Name", 1 }, { "Service-Type", 6 }, { "Filter-Id", 11 }, { "Reply-Message", 18 },
            { "Class", 25 }, { "Tunnel-Private-Group-Id", 81 }
        };
        private static readonly int[] IntegerTypes = { 5, 6, 7, 10, 12, 13, 15, 16, 27, 28, 29, 61, 62, 85 };

        public int Type;
        public long Vendor = -1;
        public string Pattern;
        public string[] Groups;

        /// <summary>
        /// Parses a rule; throws FormatException with a readable message.
        /// </summary>
        public static GroupMapping Parse(string rule)
        {
            int arrow = rule.IndexOf("->", StringComparison.Ordinal);
            int eq = rule.IndexOf('=');
            if (arrow < 0 || eq <= 0 || eq > arrow)
                throw new FormatException("Expected \"attribute=value -> group\": " + rule);

            GroupMapping m = new GroupMapping();
            string attr = rule.Substring(0, eq).Trim();
            m.Pattern = rule.Substring(eq + 1, arrow - eq - 1).Trim();
            m.Groups = rule.Substring(arrow + 2).Split(',').Select(g => g.Trim()).Where(g => g.Length > 0).ToArray();
            if (m.Pattern.Length == 0 || m.Groups.Length == 0)
                throw new FormatException("Value or group missing: " + rule);

            string[] parts = attr.Split(':');
            int type;
            uint vendor;
            if (parts.Length == 3 && parts[0].Equals("vendor", StringComparison.OrdinalIgnoreCase) &&
                uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out vendor) &&
                int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out type) && type >= 1 && type <= 255)
            {
                m.Vendor = vendor;
                m.Type = type;
            }
            else if (Names.TryGetValue(attr.Replace('_', '-'), out type))
                m.Type = type;
            else if (int.TryParse(attr, NumberStyles.None, CultureInfo.InvariantCulture, out type) && type >= 1 && type <= 255)
                m.Type = type;
            else
                throw new FormatException(string.Format("Unknown attribute \"{0}\". Use {1}, a number or vendor:id:type.", attr, string.Join(", ", Names.Keys.ToArray())));
            return m;
        }

        public static string Validate(string[] rules)
        {
            foreach (string r in rules)
            {
                try { Parse(r); }
                catch (FormatException e) { return e.Message; }
            }
            return null;
        }

        /// <summary>
        /// Groups for all rules that match the response.  Invalid rules are reported to onError.
        /// </summary>
        public static List<string> Evaluate(string[] rules, byte[] response, Action<string> onError)
        {
            List<string> groups = new List<string>();
            List<RawAttribute> attributes = RawAttribute.Parse(response);
            if (attributes == null)
                return groups;
            foreach (string r in rules)
            {
                GroupMapping m;
                try { m = Parse(r); }
                catch (FormatException e)
                {
                    if (onError != null) onError(e.Message);
                    continue;
                }
                Regex regex = new Regex("^" + Regex.Escape(m.Pattern).Replace(@"\*", ".*").Replace(@"\?", ".") + "$",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline);
                foreach (string value in m.Values(attributes))
                {
                    if (!regex.IsMatch(value))
                        continue;
                    foreach (string g in m.Groups)
                    {
                        string group = g.Replace("%v", value).Trim();
                        if (group.Length > 0 && !groups.Contains(group, StringComparer.OrdinalIgnoreCase))
                            groups.Add(group);
                    }
                }
            }
            return groups;
        }

        private IEnumerable<string> Values(List<RawAttribute> attributes)
        {
            foreach (RawAttribute a in attributes)
            {
                if (Vendor >= 0)
                {
                    if (a.Type != 26 || a.Value.Length < 6 || RawAttribute.ToUInt(a.Value, 0) != Vendor)
                        continue;
                    List<RawAttribute> inner = RawAttribute.ParseList(a.Value, 4, a.Value.Length);
                    if (inner == null) continue;
                    foreach (RawAttribute i in inner.Where(i => i.Type == Type))
                        yield return Text(i.Value, 0);
                }
                else if (a.Type == Type)
                {
                    if (IntegerTypes.Contains(Type) && a.Value.Length == 4)
                        yield return RawAttribute.ToUInt(a.Value, 0).ToString(CultureInfo.InvariantCulture);
                    else if (Type == 81 && a.Value.Length > 0 && a.Value[0] < 0x20)
                        yield return Text(a.Value, 1); // skip the tag
                    else
                        yield return Text(a.Value, 0);
                }
            }
        }

        private static string Text(byte[] v, int start)
        {
            return Encoding.UTF8.GetString(v, start, v.Length - start).TrimEnd('\0');
        }
    }
}
