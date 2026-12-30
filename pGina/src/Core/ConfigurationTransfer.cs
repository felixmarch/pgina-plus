using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

using Microsoft.Win32;

using pGina.Shared.Settings;

namespace pGina.Core
{
    /// <summary>
    /// Result of an export or import of the configuration.
    /// </summary>
    public class ConfigurationTransferResult
    {
        /// <summary>Number of settings exported or imported.</summary>
        public int Settings { get; internal set; }
        /// <summary>Number of secret settings exported or imported.</summary>
        public int Secrets { get; internal set; }
        /// <summary>Settings that were left out, with the reason.</summary>
        public List<string> Skipped { get; internal set; }

        internal ConfigurationTransferResult()
        {
            Skipped = new List<string>();
        }
    }

    /// <summary>
    /// Exports the settings in HKLM\SOFTWARE\pGina3 to an XML file and imports them again,
    /// also on another computer.
    ///
    /// Secrets (DPAPI protected settings) are decrypted on export and encrypted again
    /// with a key derived from a passphrase (PBKDF2-SHA256, AES-256-CBC).  The whole file
    /// is then protected against changes with HMAC-SHA256.  Without a passphrase the
    /// secrets are left out.
    /// </summary>
    public static class ConfigurationTransfer
    {
        public const int MinimumPassphraseLength = 8;
        internal const string RootName = "pGinaConfiguration";
        private const int FormatVersion = 1;
        internal static int Iterations = 200000;
        private const int MaxIterations = 10000000;

        private const string InstallDirToken = "{PGINA_INSTALLDIR}";
        private const string MachineToken = "{PGINA_COMPUTERNAME}";

        // DPAPI blob header: version 1 and the provider GUID df9d8cd0-1501-11d1-8c7a-00c04fc297eb
        private const string DpapiPrefix = "AQAAANCMnd8BFdERjHoAwE/Cl+s";
        private static readonly Regex DpapiPattern = new Regex(Regex.Escape(DpapiPrefix) + "[A-Za-z0-9+/]*={0,2}");

        private const string LocalMachinePlugin = @"Plugins\12fa152d-a2e3-4c8d-9535-5dcd49dfcb6d";
        private const string DriveMapperPlugin = @"Plugins\534eaabf-ab1f-4b0e-9b28-dc77f3494a78";
        private const string SingleUserPlugin = @"Plugins\81f8034e-e278-4754-b10c-7066656de5b7";
        private const string SingleUserSwitcherPlugin = @"Plugins\7231f5c3-ea88-4790-8733-65a904cbd967";

        /// <summary>
        /// Writes the configuration of this computer to a file.
        /// </summary>
        /// <param name="passphrase">protects the secrets; null or empty leaves the secrets out</param>
        public static ConfigurationTransferResult Export(string file, string passphrase)
        {
            ConfigurationTransferResult result = new ConfigurationTransferResult();
            List<ConfigValue> values = new List<ConfigValue>();
            using (RegistryKey key = Registry.LocalMachine.OpenSubKey(pGinaDynamicSettings.pGinaRoot))
            {
                if (key == null)
                    throw new InvalidOperationException("There is no pGina configuration on this computer.");
                ReadKey(key, "", values);
            }
            string xml = ExportToString(values, passphrase, InstallDir(), Environment.MachineName, result);
            File.WriteAllText(file, xml, new UTF8Encoding(false));
            return result;
        }

        /// <summary>
        /// true if the file contains protected secrets and needs a passphrase.
        /// </summary>
        public static bool RequiresPassphrase(string file)
        {
            return Parse(File.ReadAllText(file)).Element("protection") != null;
        }

        /// <summary>
        /// Checks that the file is valid and the passphrase is correct, without changing anything.
        /// </summary>
        public static ConfigurationTransferResult Validate(string file, string passphrase)
        {
            ConfigurationTransferResult result = new ConfigurationTransferResult();
            ImportFromString(File.ReadAllText(file), passphrase, InstallDir(), Environment.MachineName, result);
            return result;
        }

        /// <summary>
        /// Writes the settings of the file to this computer.  Settings that are not in the
        /// file keep their current value.  Nothing is written if the file is invalid.
        /// </summary>
        public static ConfigurationTransferResult Import(string file, string passphrase)
        {
            ConfigurationTransferResult result = new ConfigurationTransferResult();
            List<ConfigValue> values = ImportFromString(File.ReadAllText(file), passphrase, InstallDir(), Environment.MachineName, result);
            bool restartBefore = ServiceRecovery.Enabled;
            using (RegistryKey root = Registry.LocalMachine.CreateSubKey(pGinaDynamicSettings.pGinaRoot))
            {
                foreach (ConfigValue v in values)
                {
                    using (RegistryKey key = v.Key.Length == 0 ? null : root.CreateSubKey(v.Key))
                        (key ?? root).SetValue(v.Name, v.Data, v.Kind);
                }
            }
            if (restartBefore && !ServiceRecovery.Enabled)
                ServiceRecovery.Configure(false);
            else
                ServiceRecovery.ApplyIfEnabled();
            return result;
        }

        private static string InstallDir()
        {
            return Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        }

        private static void ReadKey(RegistryKey key, string path, List<ConfigValue> values)
        {
            foreach (string name in key.GetValueNames().OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
            {
                RegistryValueKind kind = key.GetValueKind(name);
                values.Add(new ConfigValue(path, name, kind, key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames)));
            }
            foreach (string sub in key.GetSubKeyNames().OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
            {
                if (path.Length == 0 && Is(sub, OfflineLogonCache.KeyName))
                    continue;
                using (RegistryKey child = key.OpenSubKey(sub))
                    if (child != null)
                        ReadKey(child, path.Length == 0 ? sub : path + "\\" + sub, values);
            }
        }

        private static bool Is(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// State of one computer that must not be copied to another.
        /// </summary>
        private static bool IsMachineState(string key, string name)
        {
            if (key.Length == 0)
                return Is(name, "LastUsername");
            if (Is(key, OfflineLogonCache.KeyName) || key.StartsWith(OfflineLogonCache.KeyName + "\\", StringComparison.OrdinalIgnoreCase))
                return true;
            return Is(key, LocalMachinePlugin) && (Is(name, "CleanupUsers") || Is(name, "ManagedAccounts"));
        }

        private static bool IsComputerNameSetting(string key, string name)
        {
            return (Is(key, SingleUserPlugin) || Is(key, SingleUserSwitcherPlugin)) && Is(name, "Domain");
        }

        // ------------------------------------------------------------------ export

        internal static string ExportToString(IEnumerable<ConfigValue> values, string passphrase, string installDir, string machine, ConfigurationTransferResult result)
        {
            bool protect = !string.IsNullOrEmpty(passphrase);
            if (protect && passphrase.Length < MinimumPassphraseLength)
                throw new ArgumentException(string.Format("The passphrase must have at least {0} characters.", MinimumPassphraseLength));

            Protection protection = protect ? Protection.Create(passphrase, Iterations) : null;

            XElement root = new XElement(RootName,
                new XAttribute("version", FormatVersion),
                new XAttribute("product", ProductInfo.FullName),
                new XAttribute("created", DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)));
            if (protection != null)
                root.Add(protection.ToXml());

            foreach (IGrouping<string, ConfigValue> group in values.GroupBy(v => v.Key, StringComparer.OrdinalIgnoreCase))
            {
                XElement keyElement = new XElement("key", new XAttribute("path", group.Key));
                foreach (ConfigValue v in group)
                {
                    if (IsMachineState(v.Key, v.Name))
                        continue;
                    string id = v.Key + "\\" + v.Name;
                    XElement e = new XElement("value", new XAttribute("name", v.Name));
                    try
                    {
                        switch (v.Kind)
                        {
                            case RegistryValueKind.DWord:
                                e.Add(new XAttribute("type", "dword"), ((int)v.Data).ToString(CultureInfo.InvariantCulture));
                                break;
                            case RegistryValueKind.QWord:
                                e.Add(new XAttribute("type", "qword"), ((long)v.Data).ToString(CultureInfo.InvariantCulture));
                                break;
                            case RegistryValueKind.Binary:
                                e.Add(new XAttribute("type", "binary"), Convert.ToBase64String((byte[])v.Data));
                                break;
                            case RegistryValueKind.String:
                            case RegistryValueKind.ExpandString:
                            case RegistryValueKind.MultiString:
                                if (!ExportText(v, e, protection, installDir, machine, result))
                                    continue;
                                break;
                            default:
                                result.Skipped.Add(id + ": unsupported registry type");
                                continue;
                        }
                    }
                    catch (Exception ex)
                    {
                        if (!(ex is CryptographicException) && !(ex is FormatException))
                            throw;
                        result.Skipped.Add(id + ": the secret can't be decrypted on this computer");
                        continue;
                    }
                    keyElement.Add(e);
                    result.Settings++;
                }
                if (keyElement.HasElements)
                    root.Add(keyElement);
            }

            if (protection != null)
                root.Add(new XElement("mac", Convert.ToBase64String(protection.Mac(root))));

            StringBuilder sb = new StringBuilder();
            XmlWriterSettings ws = new XmlWriterSettings { Indent = true, OmitXmlDeclaration = true, NewLineHandling = NewLineHandling.Entitize };
            using (XmlWriter w = XmlWriter.Create(sb, ws))
                root.Save(w);
            return "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" + sb.ToString() + "\r\n";
        }

        private static bool ExportText(ConfigValue v, XElement e, Protection protection, string installDir, string machine, ConfigurationTransferResult result)
        {
            bool multi = v.Kind == RegistryValueKind.MultiString;
            string[] items = multi ? (string[])v.Data : new string[] { (string)v.Data ?? "" };
            string type = multi ? "multistring" : v.Kind == RegistryValueKind.ExpandString ? "expandstring" : "string";
            e.Add(new XAttribute("type", type));

            bool dpapi = items.Any(i => DpapiPattern.IsMatch(i));
            // the Drive Mapper plugin keeps custom passwords in plain text inside its JSON
            bool plainSecret = !dpapi && Is(v.Key, DriveMapperPlugin) && Is(v.Name, "Maps") &&
                items.Any(i => Regex.IsMatch(i, "\"Password\"\\s*:\\s*\"(?!\")"));

            if (dpapi && !multi && protection == null && IsEmptySecret(items[0]))
            {
                // an empty secret (the default of many settings) needs no protection
                e.Add(new XAttribute("secret", "empty"));
                return true;
            }

            if (dpapi || plainSecret)
            {
                if (protection == null)
                {
                    result.Skipped.Add(v.Key + "\\" + v.Name + ": secret left out (no passphrase)");
                    return false;
                }
                XElement secret = new XElement("secret", new XAttribute("key", v.Key), new XAttribute("name", v.Name));
                foreach (string item in items)
                {
                    XElement s = new XElement("item");
                    int pos = 0;
                    if (dpapi)
                    {
                        foreach (Match m in DpapiPattern.Matches(item))
                        {
                            byte[] plain = ProtectedData.Unprotect(Convert.FromBase64String(m.Value), null, DataProtectionScope.LocalMachine);
                            s.Add(new XElement("text", B64(item.Substring(pos, m.Index - pos))));
                            s.Add(new XElement("dpapi", Convert.ToBase64String(plain)));
                            pos = m.Index + m.Length;
                        }
                    }
                    s.Add(new XElement("text", B64(item.Substring(pos))));
                    secret.Add(s);
                }
                e.Add(new XAttribute("secret", "true"));
                e.Value = protection.Encrypt(Encoding.UTF8.GetBytes(secret.ToString(SaveOptions.DisableFormatting)));
                result.Secrets++;
                return true;
            }

            foreach (string original in items)
            {
                string item = original;
                if (v.Key.Length == 0 && (Is(v.Name, "PluginDirectories") || Is(v.Name, "TileImage")))
                    item = ReplacePrefix(item, installDir, InstallDirToken);
                else if (IsComputerNameSetting(v.Key, v.Name) && Is(item, machine))
                    item = MachineToken;

                XElement target = e;
                if (multi)
                {
                    target = new XElement("item");
                    e.Add(target);
                }
                if (IsXmlSafe(item))
                    target.Value = item;
                else
                {
                    target.Add(new XAttribute("encoding", "base64"));
                    target.Value = B64(item);
                }
            }
            return true;
        }

        private static bool IsEmptySecret(string value)
        {
            Match m = DpapiPattern.Match(value);
            if (!m.Success || m.Length != value.Length)
                return false;
            try
            {
                return ProtectedData.Unprotect(Convert.FromBase64String(value), null, DataProtectionScope.LocalMachine).Length == 0;
            }
            catch (FormatException)
            {
                return false;
            }
        }

        private static string ReplacePrefix(string path, string prefix, string replacement)
        {
            if (string.IsNullOrEmpty(prefix) || !path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return path;
            if (path.Length > prefix.Length && path[prefix.Length] != '\\')
                return path;
            return replacement + path.Substring(prefix.Length);
        }

        private static bool IsXmlSafe(string s)
        {
            try { XmlConvert.VerifyXmlChars(s); }
            catch (XmlException) { return false; }
            return s.IndexOf('\r') < 0;
        }

        private static string B64(string s) { return Convert.ToBase64String(Encoding.UTF8.GetBytes(s)); }
        private static string FromB64(string s) { return Encoding.UTF8.GetString(Convert.FromBase64String(s)); }

        // ------------------------------------------------------------------ import

        private static XElement Parse(string xml)
        {
            XmlReaderSettings rs = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            XElement root;
            try
            {
                using (XmlReader r = XmlReader.Create(new StringReader(xml), rs))
                    root = XElement.Load(r, LoadOptions.PreserveWhitespace);
            }
            catch (XmlException e)
            {
                throw new InvalidDataException("The file is not a valid pGina configuration file: " + e.Message);
            }
            if (root.Name != RootName)
                throw new InvalidDataException("The file is not a pGina configuration file.");
            int version;
            if (!int.TryParse((string)root.Attribute("version"), out version) || version < 1)
                throw new InvalidDataException("The configuration file has no valid version.");
            if (version > FormatVersion)
                throw new InvalidDataException("The configuration file was created by a newer version of pGina Plus.");
            return root;
        }

        internal static List<ConfigValue> ImportFromString(string xml, string passphrase, string installDir, string machine, ConfigurationTransferResult result)
        {
            XElement root = Parse(xml);
            try
            {
                Protection protection = null;
                XElement p = root.Element("protection");
                if (p != null)
                {
                    if (string.IsNullOrEmpty(passphrase))
                        throw new InvalidDataException("This configuration file is protected and needs its passphrase.");
                    protection = Protection.FromXml(p, passphrase);
                    XElement mac = root.Element("mac");
                    if (mac == null || !Crypto.FixedTimeEquals(protection.Mac(root), Convert.FromBase64String(mac.Value)))
                        throw new CryptographicException("Wrong passphrase, or the configuration file was modified.");
                }

                List<ConfigValue> values = new List<ConfigValue>();
                foreach (XElement k in root.Elements("key"))
                {
                    string key = Required(k, "path");
                    if (key.StartsWith("\\") || key.EndsWith("\\") || key.Contains("\\\\") || key.Length > 255)
                        throw new InvalidDataException("Invalid key path in the configuration file: " + key);
                    foreach (XElement e in k.Elements("value"))
                    {
                        string name = Required(e, "name");
                        string type = Required(e, "type");
                        if (IsMachineState(key, name))
                        {
                            result.Skipped.Add(key + "\\" + name + ": belongs to one computer");
                            continue;
                        }

                        ConfigValue v;
                        switch (type)
                        {
                            case "dword":
                                v = new ConfigValue(key, name, RegistryValueKind.DWord, int.Parse(e.Value, CultureInfo.InvariantCulture));
                                break;
                            case "qword":
                                v = new ConfigValue(key, name, RegistryValueKind.QWord, long.Parse(e.Value, CultureInfo.InvariantCulture));
                                break;
                            case "binary":
                                v = new ConfigValue(key, name, RegistryValueKind.Binary, Convert.FromBase64String(e.Value));
                                break;
                            case "string":
                            case "expandstring":
                            case "multistring":
                                v = ImportText(key, name, type, e, protection, installDir, machine, result);
                                break;
                            default:
                                throw new InvalidDataException("Unknown value type in the configuration file: " + type);
                        }
                        values.Add(v);
                        result.Settings++;
                    }
                }
                return values;
            }
            catch (Exception e)
            {
                if (e is FormatException || e is OverflowException || e is XmlException || e is ArgumentException)
                    throw new InvalidDataException("The configuration file is damaged: " + e.Message);
                throw;
            }
        }

        private static ConfigValue ImportText(string key, string name, string type, XElement e, Protection protection, string installDir, string machine, ConfigurationTransferResult result)
        {
            List<string> items = new List<string>();
            if ((string)e.Attribute("secret") == "empty")
            {
                items.Add(Convert.ToBase64String(ProtectedData.Protect(new byte[0], null, DataProtectionScope.LocalMachine)));
            }
            else if ((string)e.Attribute("secret") == "true")
            {
                if (protection == null)
                    throw new InvalidDataException("The configuration file contains a secret but no protection information.");
                XElement secret = XElement.Parse(Encoding.UTF8.GetString(protection.Decrypt(e.Value)));
                if ((string)secret.Attribute("key") != key || (string)secret.Attribute("name") != name)
                    throw new CryptographicException("A secret in the configuration file was moved to another setting.");
                foreach (XElement s in secret.Elements("item"))
                {
                    StringBuilder sb = new StringBuilder();
                    foreach (XElement part in s.Elements())
                    {
                        if (part.Name == "dpapi")
                            sb.Append(Convert.ToBase64String(ProtectedData.Protect(Convert.FromBase64String(part.Value), null, DataProtectionScope.LocalMachine)));
                        else
                            sb.Append(FromB64(part.Value));
                    }
                    items.Add(sb.ToString());
                }
                result.Secrets++;
            }
            else
            {
                IEnumerable<XElement> sources = type == "multistring" ? e.Elements("item") : new XElement[] { e };
                foreach (XElement s in sources)
                {
                    string item = (string)s.Attribute("encoding") == "base64" ? FromB64(s.Value) : s.Value;
                    if (key.Length == 0 && (Is(name, "PluginDirectories") || Is(name, "TileImage")))
                        item = ReplacePrefix(item, InstallDirToken, installDir);
                    else if (IsComputerNameSetting(key, name) && item == MachineToken)
                        item = machine;
                    items.Add(item);
                }
            }

            if (type == "multistring")
                return new ConfigValue(key, name, RegistryValueKind.MultiString, items.ToArray());
            if (items.Count != 1)
                throw new InvalidDataException("Invalid value in the configuration file: " + name);
            return new ConfigValue(key, name, type == "expandstring" ? RegistryValueKind.ExpandString : RegistryValueKind.String, items[0]);
        }

        private static string Required(XElement e, string attribute)
        {
            string value = (string)e.Attribute(attribute);
            if (value == null)
                throw new InvalidDataException(string.Format("The configuration file is damaged: <{0}> has no attribute {1}.", e.Name, attribute));
            return value;
        }

        // ------------------------------------------------------------------ crypto

        private class Protection
        {
            private byte[] m_salt;
            private int m_iterations;
            private byte[] m_encKey;
            private byte[] m_macKey;

            public static Protection Create(string passphrase, int iterations)
            {
                return Derive(passphrase, Crypto.RandomBytes(16), iterations);
            }

            public static Protection FromXml(XElement e, string passphrase)
            {
                if (Required(e, "method") != "pbkdf2-sha256+aes256-cbc+hmac-sha256")
                    throw new InvalidDataException("Unknown protection method in the configuration file.");
                int iterations = int.Parse(Required(e, "iterations"), CultureInfo.InvariantCulture);
                byte[] salt = Convert.FromBase64String(Required(e, "salt"));
                if (iterations < 1000 || iterations > MaxIterations || salt.Length < 8)
                    throw new InvalidDataException("Invalid protection parameters in the configuration file.");
                return Derive(passphrase, salt, iterations);
            }

            private static Protection Derive(string passphrase, byte[] salt, int iterations)
            {
                byte[] master = Crypto.Pbkdf2Sha256(Encoding.UTF8.GetBytes(passphrase), salt, iterations, 32);
                Protection p = new Protection { m_salt = salt, m_iterations = iterations };
                using (HMACSHA256 h = new HMACSHA256(master))
                {
                    p.m_encKey = h.ComputeHash(Encoding.ASCII.GetBytes("encryption"));
                    p.m_macKey = h.ComputeHash(Encoding.ASCII.GetBytes("authentication"));
                }
                return p;
            }

            public XElement ToXml()
            {
                return new XElement("protection",
                    new XAttribute("method", "pbkdf2-sha256+aes256-cbc+hmac-sha256"),
                    new XAttribute("iterations", m_iterations.ToString(CultureInfo.InvariantCulture)),
                    new XAttribute("salt", Convert.ToBase64String(m_salt)));
            }

            public string Encrypt(byte[] plain)
            {
                using (Aes aes = Aes.Create())
                {
                    aes.Key = m_encKey;
                    aes.IV = Crypto.RandomBytes(16);
                    using (ICryptoTransform t = aes.CreateEncryptor())
                        return Convert.ToBase64String(aes.IV.Concat(t.TransformFinalBlock(plain, 0, plain.Length)).ToArray());
                }
            }

            public byte[] Decrypt(string text)
            {
                byte[] data = Convert.FromBase64String(text);
                if (data.Length < 32)
                    throw new InvalidDataException("A secret in the configuration file is damaged.");
                using (Aes aes = Aes.Create())
                {
                    aes.Key = m_encKey;
                    aes.IV = data.Take(16).ToArray();
                    using (ICryptoTransform t = aes.CreateDecryptor())
                        return t.TransformFinalBlock(data, 16, data.Length - 16);
                }
            }

            /// <summary>
            /// HMAC over the content of the document, independent of indentation.
            /// </summary>
            public byte[] Mac(XElement root)
            {
                using (MemoryStream ms = new MemoryStream())
                {
                    BinaryWriter w = new BinaryWriter(ms, Encoding.UTF8);
                    Canonicalize(root, w);
                    w.Flush();
                    using (HMACSHA256 h = new HMACSHA256(m_macKey))
                        return h.ComputeHash(ms.ToArray());
                }
            }

            private static void Canonicalize(XElement e, BinaryWriter w)
            {
                w.Write(e.Name.ToString());
                XAttribute[] attributes = e.Attributes().OrderBy(a => a.Name.ToString(), StringComparer.Ordinal).ToArray();
                w.Write(attributes.Length);
                foreach (XAttribute a in attributes)
                {
                    w.Write(a.Name.ToString());
                    w.Write(a.Value);
                }
                XElement[] children = e.Elements().Where(c => c.Name != "mac").ToArray();
                w.Write(children.Length);
                if (children.Length == 0)
                {
                    // indentation inside an empty container is not content
                    bool container = e.Name == "key" || (string)e.Attribute("type") == "multistring" && e.Attribute("secret") == null;
                    w.Write(container ? "" : e.Value);
                }
                foreach (XElement c in children)
                    Canonicalize(c, w);
            }
        }
    }

    internal class ConfigValue
    {
        public string Key;
        public string Name;
        public RegistryValueKind Kind;
        public object Data;

        public ConfigValue(string key, string name, RegistryValueKind kind, object data)
        {
            Key = key;
            Name = name;
            Kind = kind;
            Data = data;
        }
    }
}
