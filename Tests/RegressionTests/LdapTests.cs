using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace pGina.RegressionTests
{
    /// <summary>
    /// LDAP plugin: password hash methods (their numbers are stored in the registry,
    /// their output in LDAP) and the certificate host name check. The plugin's
    /// classes are internal, so they are reached by reflection.
    /// </summary>
    static class LdapTests
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

        // Stored in the registry (ChangePasswordAttributes): numbers must never change.
        static readonly string[] HashMethodNames =
        {
            "PLAIN", "SHA1", "SSHA1", "NT_HASH", "MD5", "SMD5", "SHA256", "SSHA256", "SHA384", "SSHA384",
            "SHA512", "SSHA512", "LM_HASH", "TIMESTAMP_UNIX", "TIMESTAMP_SHADOW", "TIMESTAMP_NT", "AD_PASSWORD",
        };

        // Reference values computed with OpenSSL.
        const string NonAscii = "pässwörd€";

        public static void RunHashes(TestRunner t)
        {
            Assembly ldap = Program.LoadPlugin("pGina.Plugin.Ldap.dll");

            // --- enum values
            Type hashMethod = ldap.GetType("pGina.Plugin.Ldap.HashMethod", true);
            for (int i = 0; i < HashMethodNames.Length; i++)
            {
                object value = Enum.IsDefined(hashMethod, HashMethodNames[i]) ? Enum.Parse(hashMethod, HashMethodNames[i]) : null;
                t.Equal("HashMethod." + HashMethodNames[i], (long)i, value == null ? -1L : Convert.ToInt64(value));
            }
            t.Equal("number of hash methods", HashMethodNames.Length, Enum.GetNames(hashMethod).Length);

            // --- MD4 (RFC 1320 test suite), used for the NT hash
            Type md4 = ldap.GetType("pGina.Plugin.Ldap.MD4", true);
            MethodInfo md4Hash = md4.GetMethod("Hash", Any, null, new[] { typeof(byte[]) }, null);
            var md4Vectors = new[]
            {
                new[] { "", "31d6cfe0d16ae931b73c59d7e0c089c0" },
                new[] { "a", "bde52cb31de33e46245e05fbdbd6fb24" },
                new[] { "abc", "a448017aaf21d8525fc10ae87aa6729d" },
                new[] { "message digest", "d9130a8164549fe818874806e1c7014b" },
                new[] { "abcdefghijklmnopqrstuvwxyz", "d79e1c308aa5bbcdeea8ed63df412da9" },
                new[] { "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789", "043f8582f241db351ce627e153e7f0e4" },
                new[] { "12345678901234567890123456789012345678901234567890123456789012345678901234567890", "e33b4ddc9c38f2199c3e7b164fcc0536" },
            };
            foreach (string[] v in md4Vectors)
            {
                byte[] digest = (byte[])md4Hash.Invoke(null, new object[] { Encoding.ASCII.GetBytes(v[0]) });
                t.Equal("MD4(\"" + (v[0].Length > 20 ? v[0].Substring(0, 20) + "..." : v[0]) + "\")", v[1], Hex(digest));
            }

            // --- hash methods
            Type phm = ldap.GetType("pGina.Plugin.Ldap.PasswordHashMethod", true);
            IDictionary methods = (IDictionary)phm.GetField("methods", Any).GetValue(null);
            MethodInfo hash = phm.GetMethod("hash", Any);
            PropertyInfo isAd = phm.GetProperty("IsADPassword", Any);
            Func<string, string, string> h = (method, pw) =>
                (string)hash.Invoke(methods[Enum.Parse(hashMethod, method)], new object[] { pw });

            foreach (string name in HashMethodNames)
                t.Check("method " + name + " is available", methods.Contains(Enum.Parse(hashMethod, name)), "missing in PasswordHashMethod.methods");

            t.Equal("PLAIN", "password", h("PLAIN", "password"));
            t.Equal("SHA1", "{SHA}W6ph5Mm5Pz8GgiULbPgzG37mj9g=", h("SHA1", "password"));
            t.Equal("MD5", "{MD5}X03MO1qnZdYdgyfeuILPmQ==", h("MD5", "password"));
            t.Equal("SHA256", "{SHA256}XohImNooBHFR0OVvjcYpJ3NgPQ1qq73WKhHvch0VQtg=", h("SHA256", "password"));
            t.Equal("SHA256 (UTF-8)", "{SHA256}oh3zCM1HJ8z3OMKVnr1JAnTpMrVEYnSc2vnxDx9pa6I=", h("SHA256", NonAscii));
            t.Equal("SHA384", "{SHA384}qLZLq9CsqRpZvbt3YbQh1PK7OCgNOnW6DyHyvrxFWD1EbFmGYMlM5oDEfRnDB4On", h("SHA384", "password"));
            t.Equal("SHA512", "{SHA512}sQnzu7wkTrgkQZF+0G1hi5AI3Qmzvv0bXgc5THBqi7mAsdd4Xll27ASbRt9fEyavWi6m0QP9B8lThf+rDKy8hg==", h("SHA512", "password"));
            t.Equal("NT_HASH", "8846F7EAEE8FB117AD06BDD830B7586C", h("NT_HASH", "password"));
            t.Equal("NT_HASH (UTF-16)", "7F20BF6E69D97371914A8807579CAB5C", h("NT_HASH", NonAscii));
            t.Equal("LM_HASH", "E52CAC67419A9A224A3B108F3FA6CB6D", h("LM_HASH", "password"));
            t.Equal("LM_HASH (empty)", "AAD3B435B51404EEAAD3B435B51404EE", h("LM_HASH", ""));

            CheckSalted(t, h, "SSHA1", "{SSHA}", SHA1.Create());
            CheckSalted(t, h, "SMD5", "{SMD5}", MD5.Create());
            CheckSalted(t, h, "SSHA256", "{SSHA256}", SHA256.Create());
            CheckSalted(t, h, "SSHA384", "{SSHA384}", SHA384.Create());
            CheckSalted(t, h, "SSHA512", "{SSHA512}", SHA512.Create());

            DateTime now = DateTime.UtcNow;
            DateTime unix = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            CheckNear(t, "TIMESTAMP_UNIX", h("TIMESTAMP_UNIX", "x"), (long)(now - unix).TotalSeconds, 120);
            CheckNear(t, "TIMESTAMP_SHADOW", h("TIMESTAMP_SHADOW", "x"), (long)(now - unix).TotalDays, 1);
            CheckNear(t, "TIMESTAMP_NT", h("TIMESTAMP_NT", "x"), now.ToFileTimeUtc(), 120L * 10000000);

            foreach (string name in HashMethodNames)
            {
                bool ad = (bool)isAd.GetValue(methods[Enum.Parse(hashMethod, name)], null);
                t.Equal(name + " IsADPassword", name == "AD_PASSWORD", ad);
            }
        }

        static void CheckSalted(TestRunner t, Func<string, string, string> h, string method, string prefix, HashAlgorithm algorithm)
        {
            string first = h(method, "password");
            string second = h(method, "password");
            if (!first.StartsWith(prefix)) { t.Fail(method, "prefix " + prefix + " expected: " + first); return; }

            byte[] raw = Convert.FromBase64String(first.Substring(prefix.Length));
            int digestLength = algorithm.HashSize / 8;
            t.Equal(method + " salt length", 8, raw.Length - digestLength);

            byte[] salt = raw.Skip(digestLength).ToArray();
            byte[] input = Encoding.UTF8.GetBytes("password").Concat(salt).ToArray();
            byte[] expected = algorithm.ComputeHash(input);
            t.Equal(method + " digest of password+salt", Hex(expected), Hex(raw.Take(digestLength).ToArray()));
            t.Check(method + " uses a random salt", first != second, "two hashes are equal");
        }

        static void CheckNear(TestRunner t, string name, string value, long expected, long tolerance)
        {
            long actual;
            if (!long.TryParse(value, out actual)) { t.Fail(name, "not a number: " + value); return; }
            t.Check(name, Math.Abs(actual - expected) <= tolerance, string.Format("expected about {0}, got {1}", expected, actual));
        }

        public static void RunCertificateHostCheck(TestRunner t)
        {
            Assembly ldap = Program.LoadPlugin("pGina.Plugin.Ldap.dll");
            MethodInfo matches = ldap.GetType("pGina.Plugin.Ldap.LdapServer", true)
                .GetMethod("CertificateMatchesHost", Any, null, new[] { typeof(X509Certificate2), typeof(string) }, null);
            if (matches == null) { t.Fail("LdapServer.CertificateMatchesHost", "not found"); return; }

            string data = Program.RepoPath(@"Tests\RegressionTests\TestData");
            // CN=ldap1.example.com, SAN: DNS ldap.example.com, DNS *.dc.example.com, IP 10.1.2.3
            X509Certificate2 san = new X509Certificate2(Path.Combine(data, "san-cert.pem"));
            // O=Test, CN=Server.Example.COM, no SAN
            X509Certificate2 cn = new X509Certificate2(Path.Combine(data, "cn-cert.pem"));

            var cases = new[]
            {
                Tuple.Create(san, "ldap.example.com", true),
                Tuple.Create(san, "LDAP.Example.com", true),        // case-insensitive
                Tuple.Create(san, "dc1.dc.example.com", true),      // wildcard
                Tuple.Create(san, "a.b.dc.example.com", false),     // wildcard covers one label only
                Tuple.Create(san, "dc.example.com", false),
                Tuple.Create(san, "ldap1.example.com", true),       // CN
                Tuple.Create(san, "10.1.2.3", true),                // IP SAN
                Tuple.Create(san, "10.1.2.4", false),
                Tuple.Create(san, "evil.example.org", false),
                Tuple.Create(san, "ldap.example.com.evil.org", false),
                Tuple.Create(san, "", false),
                Tuple.Create(cn, "server.example.com", true),
                Tuple.Create(cn, "server.example.com.", true),      // trailing dot
                Tuple.Create(cn, "other.example.com", false),
            };
            foreach (var c in cases)
            {
                bool actual = (bool)matches.Invoke(null, new object[] { c.Item1, c.Item2 });
                string which = c.Item1 == san ? "SAN certificate" : "CN certificate";
                t.Equal(string.Format("{0} matches \"{1}\"", which, c.Item2), c.Item3, actual);
            }
        }

        static string Hex(byte[] data)
        {
            return string.Concat(data.Select(b => b.ToString("x2")).ToArray());
        }
    }
}
