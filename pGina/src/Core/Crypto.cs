using System;
using System.Security.Cryptography;

namespace pGina.Core
{
    /// <summary>
    /// Cryptographic helpers for the offline logon cache and the configuration export.
    /// (.NET 4.0 only offers PBKDF2 with SHA-1.)
    /// </summary>
    internal static class Crypto
    {
        public static byte[] RandomBytes(int count)
        {
            byte[] data = new byte[count];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create())
                rng.GetBytes(data);
            return data;
        }

        /// <summary>
        /// PBKDF2 with HMAC-SHA256 (RFC 8018).
        /// </summary>
        public static byte[] Pbkdf2Sha256(byte[] password, byte[] salt, int iterations, int length)
        {
            if (iterations < 1 || length < 1)
                throw new ArgumentException("Invalid PBKDF2 parameters");

            byte[] result = new byte[length];
            using (HMACSHA256 hmac = new HMACSHA256(password))
            {
                byte[] input = new byte[salt.Length + 4];
                Buffer.BlockCopy(salt, 0, input, 0, salt.Length);
                for (int block = 1, offset = 0; offset < length; block++, offset += 32)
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
                        for (int k = 0; k < 32; k++)
                            t[k] ^= u[k];
                    }
                    Buffer.BlockCopy(t, 0, result, offset, Math.Min(32, length - offset));
                }
            }
            return result;
        }

        /// <summary>
        /// Comparison whose duration doesn't depend on the content.
        /// </summary>
        public static bool FixedTimeEquals(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length)
                return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++)
                diff |= a[i] ^ b[i];
            return diff == 0;
        }
    }
}
