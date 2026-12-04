/*
	Copyright (c) 2013, pGina Team
	All rights reserved.

	Redistribution and use in source and binary forms, with or without
	modification, are permitted provided that the following conditions are met:
		* Redistributions of source code must retain the above copyright
		  notice, this list of conditions and the following disclaimer.
		* Redistributions in binary form must reproduce the above copyright
		  notice, this list of conditions and the following disclaimer in the
		  documentation and/or other materials provided with the distribution.
		* Neither the name of the pGina Team nor the names of its contributors 
		  may be used to endorse or promote products derived from this software without 
		  specific prior written permission.

	THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
	ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
	WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
	DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE FOR ANY
	DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
	(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
	LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND
	ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
	(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
	SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Security.Cryptography;

namespace pGina.Plugin.Ldap
{
    // The numeric values are stored in the registry (ChangePasswordAttributes),
    // so existing values must never change.  New methods are appended.
    enum HashMethod
    {
        PLAIN = 0,
        SHA1 = 1,
        SSHA1 = 2,
        NT_HASH = 3,
        // ---- methods ported from the pGina fork (MutonUfoAI/pgina) ----
        MD5 = 4,
        SMD5 = 5,
        SHA256 = 6,
        SSHA256 = 7,
        SHA384 = 8,
        SSHA384 = 9,
        SHA512 = 10,
        SSHA512 = 11,
        LM_HASH = 12,
        TIMESTAMP_UNIX = 13,
        TIMESTAMP_SHADOW = 14,
        TIMESTAMP_NT = 15,
        AD_PASSWORD = 16,
    }

    abstract class PasswordHashMethod
    {
        public string Name { get { return m_name; } }
        protected string m_name;

        public HashMethod Method { get { return m_method; } }
        protected HashMethod m_method;

        public static Dictionary<HashMethod, PasswordHashMethod> methods;

        static PasswordHashMethod()
        {
            methods = new Dictionary<HashMethod, PasswordHashMethod>();
            methods.Add(HashMethod.PLAIN, new PasswordHashMethodPlain());
            methods.Add(HashMethod.SHA1, new PasswordHashMethodDigest(HashMethod.SHA1, "SHA1", "{SHA}", false, () => new SHA1Managed()));
            methods.Add(HashMethod.SSHA1, new PasswordHashMethodDigest(HashMethod.SSHA1, "SSHA1 (Salted SHA1)", "{SSHA}", true, () => new SHA1Managed()));
            methods.Add(HashMethod.NT_HASH, new PasswordHashMethodNTHash());
            methods.Add(HashMethod.MD5, new PasswordHashMethodDigest(HashMethod.MD5, "MD5", "{MD5}", false, () => new MD5CryptoServiceProvider()));
            methods.Add(HashMethod.SMD5, new PasswordHashMethodDigest(HashMethod.SMD5, "SMD5 (Salted MD5)", "{SMD5}", true, () => new MD5CryptoServiceProvider()));
            methods.Add(HashMethod.SHA256, new PasswordHashMethodDigest(HashMethod.SHA256, "SHA256", "{SHA256}", false, () => new SHA256Managed()));
            methods.Add(HashMethod.SSHA256, new PasswordHashMethodDigest(HashMethod.SSHA256, "SSHA256 (Salted SHA256)", "{SSHA256}", true, () => new SHA256Managed()));
            methods.Add(HashMethod.SHA384, new PasswordHashMethodDigest(HashMethod.SHA384, "SHA384", "{SHA384}", false, () => new SHA384Managed()));
            methods.Add(HashMethod.SSHA384, new PasswordHashMethodDigest(HashMethod.SSHA384, "SSHA384 (Salted SHA384)", "{SSHA384}", true, () => new SHA384Managed()));
            methods.Add(HashMethod.SHA512, new PasswordHashMethodDigest(HashMethod.SHA512, "SHA512", "{SHA512}", false, () => new SHA512Managed()));
            methods.Add(HashMethod.SSHA512, new PasswordHashMethodDigest(HashMethod.SSHA512, "SSHA512 (Salted SHA512)", "{SSHA512}", true, () => new SHA512Managed()));
            methods.Add(HashMethod.LM_HASH, new PasswordHashMethodLMHash());
            methods.Add(HashMethod.TIMESTAMP_UNIX, new PasswordTimestamp(HashMethod.TIMESTAMP_UNIX, "Timestamp: seconds since 1970 (e.g. sambaPwdLastSet)"));
            methods.Add(HashMethod.TIMESTAMP_SHADOW, new PasswordTimestamp(HashMethod.TIMESTAMP_SHADOW, "Timestamp: days since 1970 (e.g. shadowLastChange)"));
            methods.Add(HashMethod.TIMESTAMP_NT, new PasswordTimestamp(HashMethod.TIMESTAMP_NT, "Timestamp: 100ns ticks since 1601 (e.g. pwdLastSet)"));
            methods.Add(HashMethod.AD_PASSWORD, new PasswordADPassword());
        }

        public abstract string hash(string pw);

        /// <summary>
        /// true if this method does not write an attribute but changes an
        /// Active Directory password (see PasswordADPassword)
        /// </summary>
        public virtual bool IsADPassword { get { return false; } }

        public override string ToString()
        {
            return m_name;
        }

        protected static byte[] randomSalt(int len)
        {
            byte[] salt = new byte[len];
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider())
            {
                rng.GetBytes(salt);
            }
            return salt;
        }

        protected static string ToHex(byte[] data)
        {
            return string.Concat(data.Select(b => b.ToString("X2")));
        }
    }

    class PasswordHashMethodPlain : PasswordHashMethod
    {
        public PasswordHashMethodPlain()
        {
            m_name = "Plain Text";
            m_method = HashMethod.PLAIN;
        }

        public override string hash(string pw)
        {
            return pw;
        }
    }

    /// <summary>
    /// {SHA}, {SSHA}, {MD5}, {SMD5}, {SHA256}... style hashes (RFC 2307 / OpenLDAP).
    /// The salted variants append an 8 byte random salt to the password before
    /// hashing and to the digest after hashing.
    /// </summary>
    class PasswordHashMethodDigest : PasswordHashMethod
    {
        private string m_prefix;
        private bool m_salted;
        private Func<HashAlgorithm> m_factory;

        public PasswordHashMethodDigest(HashMethod method, string name, string prefix, bool salted, Func<HashAlgorithm> factory)
        {
            m_method = method;
            m_name = name;
            m_prefix = prefix;
            m_salted = salted;
            m_factory = factory;
        }

        public override string hash(string pw)
        {
            byte[] password = Encoding.UTF8.GetBytes(pw ?? "");
            byte[] salt = m_salted ? randomSalt(8) : new byte[0];

            byte[] input = new byte[password.Length + salt.Length];
            password.CopyTo(input, 0);
            salt.CopyTo(input, password.Length);

            byte[] digest;
            using (HashAlgorithm algorithm = m_factory())
            {
                digest = algorithm.ComputeHash(input);
            }

            byte[] result = new byte[digest.Length + salt.Length];
            digest.CopyTo(result, 0);
            salt.CopyTo(result, digest.Length);

            return m_prefix + Convert.ToBase64String(result);
        }
    }

    class PasswordHashMethodNTHash : PasswordHashMethod
    {
        public PasswordHashMethodNTHash()
        {
            m_name = "NT Hash (sambaNTPassword, MD4)";
            m_method = HashMethod.NT_HASH;
        }

        public override string hash(string pw)
        {
            // We want Unicode here (UTF-16)
            byte[] password = Encoding.Unicode.GetBytes(pw ?? "");
            return ToHex(MD4.Hash(password));
        }
    }

    class PasswordHashMethodLMHash : PasswordHashMethod
    {
        public PasswordHashMethodLMHash()
        {
            m_name = "LM Hash (sambaLMPassword, DES, insecure)";
            m_method = HashMethod.LM_HASH;
        }

        public override string hash(string pw)
        {
            string password = (pw ?? "").ToUpperInvariant();
            if (password.Length > 14)
                password = password.Substring(0, 14);

            return ToHex(LMHash.Compute(password));
        }
    }

    /// <summary>
    /// Writes the current time instead of a password hash, e.g. to update the
    /// "last password change" attribute.
    /// </summary>
    class PasswordTimestamp : PasswordHashMethod
    {
        private static readonly DateTime UnixEpoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        private static readonly DateTime NtEpoch = new DateTime(1601, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        public PasswordTimestamp(HashMethod method, string name)
        {
            m_method = method;
            m_name = name;
        }

        public override string hash(string pw)
        {
            DateTime now = DateTime.UtcNow;
            switch (m_method)
            {
                case HashMethod.TIMESTAMP_SHADOW:
                    return ((long)Math.Floor((now - UnixEpoch).TotalDays)).ToString();
                case HashMethod.TIMESTAMP_NT:
                    return (now - NtEpoch).Ticks.ToString();
                default:
                    return ((long)Math.Floor((now - UnixEpoch).TotalSeconds)).ToString();
            }
        }
    }

    /// <summary>
    /// Changes the password of an Active Directory account (NetUserChangePassword)
    /// instead of writing an LDAP attribute.  The attribute name is ignored.
    /// </summary>
    class PasswordADPassword : PasswordHashMethod
    {
        public PasswordADPassword()
        {
            m_name = "Active Directory password (attribute name is ignored)";
            m_method = HashMethod.AD_PASSWORD;
        }

        public override bool IsADPassword { get { return true; } }

        public override string hash(string pw)
        {
            return pw;
        }
    }

    /// <summary>
    /// MD4 message digest (RFC 1320), used for the NT hash.
    /// Replaces the BouncyCastle MD4Digest, so the plugin no longer depends on BouncyCastle.
    /// </summary>
    static class MD4
    {
        private static uint F(uint x, uint y, uint z) { return (x & y) | (~x & z); }
        private static uint G(uint x, uint y, uint z) { return (x & y) | (x & z) | (y & z); }
        private static uint H(uint x, uint y, uint z) { return x ^ y ^ z; }
        private static uint Rotl(uint x, int s) { return (x << s) | (x >> (32 - s)); }

        public static byte[] Hash(byte[] input)
        {
            uint a = 0x67452301, b = 0xefcdab89, c = 0x98badcfe, d = 0x10325476;

            // padding: 0x80, zeros, 64 bit little endian bit length
            long bitLength = (long)input.Length * 8;
            int paddedLength = ((input.Length + 8) / 64 + 1) * 64;
            byte[] msg = new byte[paddedLength];
            Array.Copy(input, msg, input.Length);
            msg[input.Length] = 0x80;
            for (int i = 0; i < 8; i++)
                msg[paddedLength - 8 + i] = (byte)(bitLength >> (8 * i));

            uint[] x = new uint[16];
            for (int offset = 0; offset < paddedLength; offset += 64)
            {
                for (int i = 0; i < 16; i++)
                {
                    int p = offset + i * 4;
                    x[i] = (uint)(msg[p] | (msg[p + 1] << 8) | (msg[p + 2] << 16) | (msg[p + 3] << 24));
                }

                uint aa = a, bb = b, cc = c, dd = d;

                // round 1
                for (int i = 0; i < 16; i += 4)
                {
                    a = Rotl(a + F(b, c, d) + x[i], 3);
                    d = Rotl(d + F(a, b, c) + x[i + 1], 7);
                    c = Rotl(c + F(d, a, b) + x[i + 2], 11);
                    b = Rotl(b + F(c, d, a) + x[i + 3], 19);
                }

                // round 2
                for (int i = 0; i < 4; i++)
                {
                    a = Rotl(a + G(b, c, d) + x[i] + 0x5A827999, 3);
                    d = Rotl(d + G(a, b, c) + x[i + 4] + 0x5A827999, 5);
                    c = Rotl(c + G(d, a, b) + x[i + 8] + 0x5A827999, 9);
                    b = Rotl(b + G(c, d, a) + x[i + 12] + 0x5A827999, 13);
                }

                // round 3
                foreach (int i in new int[] { 0, 2, 1, 3 })
                {
                    a = Rotl(a + H(b, c, d) + x[i] + 0x6ED9EBA1, 3);
                    d = Rotl(d + H(a, b, c) + x[i + 8] + 0x6ED9EBA1, 9);
                    c = Rotl(c + H(d, a, b) + x[i + 4] + 0x6ED9EBA1, 11);
                    b = Rotl(b + H(c, d, a) + x[i + 12] + 0x6ED9EBA1, 15);
                }

                a += aa; b += bb; c += cc; d += dd;
            }

            byte[] result = new byte[16];
            uint[] state = new uint[] { a, b, c, d };
            for (int i = 0; i < 4; i++)
            {
                result[i * 4] = (byte)state[i];
                result[i * 4 + 1] = (byte)(state[i] >> 8);
                result[i * 4 + 2] = (byte)(state[i] >> 16);
                result[i * 4 + 3] = (byte)(state[i] >> 24);
            }
            return result;
        }
    }

    /// <summary>
    /// LAN Manager hash (ported from the pGina fork).  Insecure, only for legacy systems.
    /// </summary>
    static class LMHash
    {
        private static readonly byte[] magic = { 0x4B, 0x47, 0x53, 0x21, 0x40, 0x23, 0x24, 0x25 }; // "KGS!@#$%"

        public static byte[] Compute(string password)
        {
            byte[] pass = new byte[14];
            byte[] bytes = Encoding.ASCII.GetBytes(password.ToUpperInvariant());
            Array.Copy(bytes, pass, Math.Min(bytes.Length, 14));

            byte[] result = new byte[16];
            Array.Copy(EncryptHalf(pass, 0), 0, result, 0, 8);
            Array.Copy(EncryptHalf(pass, 7), 0, result, 8, 8);
            return result;
        }

        private static byte[] EncryptHalf(byte[] pass, int offset)
        {
            // spread 7 bytes (56 bit) over a 8 byte DES key (the parity bits are ignored)
            byte[] k = new byte[7];
            Array.Copy(pass, offset, k, 0, 7);
            byte[] key = new byte[8];
            key[0] = (byte)(k[0] & 0xFE);
            key[1] = (byte)(((k[0] << 7) | (k[1] >> 1)) & 0xFE);
            key[2] = (byte)(((k[1] << 6) | (k[2] >> 2)) & 0xFE);
            key[3] = (byte)(((k[2] << 5) | (k[3] >> 3)) & 0xFE);
            key[4] = (byte)(((k[3] << 4) | (k[4] >> 4)) & 0xFE);
            key[5] = (byte)(((k[4] << 3) | (k[5] >> 5)) & 0xFE);
            key[6] = (byte)(((k[5] << 2) | (k[6] >> 6)) & 0xFE);
            key[7] = (byte)((k[6] << 1) & 0xFE);

            using (DES des = DES.Create())
            {
                des.Mode = CipherMode.ECB;
                des.Padding = PaddingMode.None;
                // CreateEncryptor(key, iv) refuses weak keys (e.g. an empty half),
                // so use the key without the weak key check
                using (ICryptoTransform enc = CreateEncryptorAllowWeakKey(des, key))
                {
                    return enc.TransformFinalBlock(magic, 0, 8);
                }
            }
        }

        private static ICryptoTransform CreateEncryptorAllowWeakKey(DES des, byte[] key)
        {
            if (!DES.IsWeakKey(key) && !DES.IsSemiWeakKey(key))
                return des.CreateEncryptor(key, new byte[8]);

            // The weak key LM produces in practice is the all zero key of an empty
            // password half; its well known result is AAD3B435B51404EE.
            if (key.All(b => b == 0))
                return new ConstantTransform(new byte[] { 0xAA, 0xD3, 0xB4, 0x35, 0xB5, 0x14, 0x04, 0xEE });

            throw new NotSupportedException("This password results in a weak DES key, an LM hash can not be computed");
        }

        private class ConstantTransform : ICryptoTransform
        {
            private byte[] m_value;
            public ConstantTransform(byte[] value) { m_value = value; }
            public bool CanReuseTransform { get { return true; } }
            public bool CanTransformMultipleBlocks { get { return false; } }
            public int InputBlockSize { get { return 8; } }
            public int OutputBlockSize { get { return 8; } }
            public int TransformBlock(byte[] i, int io, int ic, byte[] o, int oo) { Array.Copy(m_value, 0, o, oo, 8); return 8; }
            public byte[] TransformFinalBlock(byte[] i, int io, int ic) { return (byte[])m_value.Clone(); }
            public void Dispose() { }
        }
    }
}
