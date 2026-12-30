using System;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

using log4net;

namespace pGina.Plugin.MySQLAuth
{
    /// <summary>
    /// Optional bcrypt and PBKDF2 password hashes (setting "AcceptModernHashes").
    /// Both formats describe themselves, so the hash encoding setting doesn't apply.
    /// </summary>
    internal static class ModernHashes
    {
        public const string Setting = "AcceptModernHashes";

        // limits against malformed values that would block the logon
        private const int MaxBcryptCost = 18;
        private const int MaxIterations = 10000000;

        private static readonly Regex BcryptFormat = new Regex(@"^\$2[aby]\$(\d\d)\$[./A-Za-z0-9]{53}$", RegexOptions.CultureInvariant);

        public static bool TryParseAlgorithm(string name, out PasswordHashAlgorithm alg)
        {
            switch ((name ?? "").Trim().ToUpperInvariant())
            {
                case "BCRYPT": alg = PasswordHashAlgorithm.BCRYPT; return true;
                case "PBKDF2": alg = PasswordHashAlgorithm.PBKDF2; return true;
            }
            alg = PasswordHashAlgorithm.NONE;
            return false;
        }

        public static bool Verify(PasswordHashAlgorithm alg, string password, string stored)
        {
            try
            {
                stored = (stored ?? "").Trim();
                return alg == PasswordHashAlgorithm.BCRYPT ? VerifyBcrypt(password, stored) : VerifyPbkdf2(password, stored);
            }
            catch (Exception e)
            {
                LogManager.GetLogger("MySQLAuth.UserEntry").ErrorFormat("Unable to check the {0} hash: {1}", alg, e.Message);
                return false;
            }
        }

        public static bool VerifyBcrypt(string password, string stored)
        {
            Match m = BcryptFormat.Match(stored);
            if (!m.Success)
                throw new FormatException("expected a bcrypt hash such as $2b$12$...");
            int cost = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            if (cost < 4 || cost > MaxBcryptCost)
                throw new FormatException("bcrypt cost " + cost + " is outside 4.." + MaxBcryptCost);

            Assembly lib = pGina.Plugin.Common.MySql.OptionalLibraries.Load("BCrypt.Net-Next");
            Type hashType = lib.GetType("BCrypt.Net.HashType", true);
            MethodInfo verify = lib.GetType("BCrypt.Net.BCrypt", true).GetMethod("Verify",
                new Type[] { typeof(string), typeof(string), typeof(bool), hashType });
            try
            {
                return (bool)verify.Invoke(null, new object[] { password, stored, false, Enum.ToObject(hashType, 0) });
            }
            catch (TargetInvocationException e)
            {
                throw e.InnerException;
            }
        }

        /// <summary>
        /// Accepts
        ///   Django:   pbkdf2_sha256$iterations$salt$base64hash   (also pbkdf2_sha1, pbkdf2_sha512)
        ///   passlib:  $pbkdf2-sha256$iterations$salt$hash        (also -sha512 and $pbkdf2$ = SHA-1)
        ///   LDAP:     {PBKDF2-SHA256}iterations$salt$hash        (also -SHA1, -SHA512)
        /// </summary>
        public static bool VerifyPbkdf2(string password, string stored)
        {
            string digest;
            int iterations;
            byte[] salt, expected;
            ParsePbkdf2(stored, out digest, out iterations, out salt, out expected);
            byte[] actual = Pbkdf2(digest, Encoding.UTF8.GetBytes(password), salt, iterations, expected.Length);
            int diff = 0;
            for (int i = 0; i < expected.Length; i++)
                diff |= expected[i] ^ actual[i];
            return diff == 0;
        }

        private static void ParsePbkdf2(string stored, out string digest, out int iterations, out byte[] salt, out byte[] hash)
        {
            string count;
            Match ldap = Regex.Match(stored, @"^\{PBKDF2-(SHA1|SHA256|SHA512)\}(.+)$", RegexOptions.IgnoreCase);
            if (ldap.Success)
                stored = "$pbkdf2-" + ldap.Groups[1].Value.ToLowerInvariant() + "$" + ldap.Groups[2].Value;

            string[] p = stored.Split('$');
            if (p.Length == 5 && p[0].Length == 0)
            {
                switch (p[1].ToLowerInvariant())
                {
                    case "pbkdf2":
                    case "pbkdf2-sha1": digest = "SHA1"; break;
                    case "pbkdf2-sha256": digest = "SHA256"; break;
                    case "pbkdf2-sha512": digest = "SHA512"; break;
                    default: throw new FormatException("unknown PBKDF2 variant " + p[1]);
                }
                count = p[2];
                salt = FromAdaptedBase64(p[3]);
                hash = FromAdaptedBase64(p[4]);
            }
            else if (p.Length == 4)
            {
                switch (p[0].ToLowerInvariant())
                {
                    case "pbkdf2_sha1": digest = "SHA1"; break;
                    case "pbkdf2_sha256": digest = "SHA256"; break;
                    case "pbkdf2_sha512": digest = "SHA512"; break;
                    default: throw new FormatException("unknown PBKDF2 variant " + p[0]);
                }
                count = p[1];
                salt = Encoding.UTF8.GetBytes(p[2]);
                hash = Convert.FromBase64String(p[3]);
            }
            else
                throw new FormatException("expected pbkdf2_sha256$iterations$salt$hash or $pbkdf2-sha256$iterations$salt$hash");

            if (!int.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out iterations) || iterations < 1 || iterations > MaxIterations)
                throw new FormatException("invalid number of PBKDF2 iterations");
            if (salt.Length == 0 || hash.Length < 16 || hash.Length > 128)
                throw new FormatException("invalid length of the PBKDF2 salt or hash");
        }

        // passlib and OpenLDAP write '.' for '+' and omit the padding
        private static byte[] FromAdaptedBase64(string s)
        {
            s = s.Replace('.', '+');
            if (s.Length % 4 != 0)
                s = s.PadRight(s.Length + 4 - s.Length % 4, '=');
            return Convert.FromBase64String(s);
        }

        public static byte[] Pbkdf2(string digest, byte[] password, byte[] salt, int iterations, int length)
        {
            // .NET 4.7.2 and later have a faster built-in implementation
            Type nameType = typeof(object).Assembly.GetType("System.Security.Cryptography.HashAlgorithmName");
            if (nameType != null && salt.Length >= 8)
            {
                ConstructorInfo ctor = typeof(Rfc2898DeriveBytes).GetConstructor(new Type[] { typeof(byte[]), typeof(byte[]), typeof(int), nameType });
                if (ctor != null)
                {
                    object name = Activator.CreateInstance(nameType, digest);
                    using (Rfc2898DeriveBytes kdf = (Rfc2898DeriveBytes)ctor.Invoke(new object[] { password, salt, iterations, name }))
                        return kdf.GetBytes(length);
                }
            }
            return Pbkdf2Managed(digest, password, salt, iterations, length);
        }

        public static byte[] Pbkdf2Managed(string digest, byte[] password, byte[] salt, int iterations, int length)
        {
            HMAC hmac;
            switch (digest)
            {
                case "SHA1": hmac = new HMACSHA1(password); break;
                case "SHA256": hmac = new HMACSHA256(password); break;
                case "SHA512": hmac = new HMACSHA512(password); break;
                default: throw new ArgumentException("Unknown digest " + digest);
            }
            using (hmac)
            {
                int size = hmac.HashSize / 8;
                byte[] result = new byte[length];
                byte[] input = new byte[salt.Length + 4];
                Buffer.BlockCopy(salt, 0, input, 0, salt.Length);
                for (int block = 1, offset = 0; offset < length; block++, offset += size)
                {
                    input[salt.Length] = (byte)(block >> 24);
                    input[salt.Length + 1] = (byte)(block >> 16);
                    input[salt.Length + 2] = (byte)(block >> 8);
                    input[salt.Length + 3] = (byte)block;
                    byte[] u = hmac.ComputeHash(input);
                    byte[] t = (byte[])u.Clone();
                    for (int i = 1; i < iterations; i++)
                    {
                        u = hmac.ComputeHash(u);
                        for (int k = 0; k < size; k++)
                            t[k] ^= u[k];
                    }
                    Buffer.BlockCopy(t, 0, result, offset, Math.Min(size, length - offset));
                }
                return result;
            }
        }
    }
}
