using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace pGina.IntegrationTests
{
    // Login server for the HttpAuth plugin (doc/plugins/httpauth.md).
    class HttpAuthServer : IDisposable
    {
        private class Account { public string Password, Groups; public bool Disabled; }
        private readonly Dictionary<string, Account> m_accounts = new Dictionary<string, Account>(StringComparer.OrdinalIgnoreCase);
        private readonly HttpListener m_listener = new HttpListener();
        public volatile bool Down;
        public int Requests;
        public readonly string Url;

        public HttpAuthServer()
        {
            TcpListener probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            Url = "http://localhost:" + port + "/login/";
            m_listener.Prefixes.Add(Url);
            m_listener.Start();
            Thread t = new Thread(Loop);
            t.IsBackground = true;
            t.Start();
        }

        public string Add(string user, params string[] groups)
        {
            string password = Util.NewPassword();
            Set(user, password, groups);
            return password;
        }

        public void Set(string user, string password, params string[] groups)
        {
            lock (m_accounts) m_accounts[user] = new Account { Password = password, Groups = string.Join(";", groups) };
        }

        public void Disable(string user) { lock (m_accounts) m_accounts[user].Disabled = true; }
        public string PasswordOf(string user) { lock (m_accounts) return m_accounts[user].Password; }

        public void Configure()
        {
            Down = false;
            PGina.Of(Plugin.HttpAuth).Set("Loginserver", Url);
        }

        private void Loop()
        {
            while (m_listener.IsListening)
            {
                try
                {
                    HttpListenerContext c = m_listener.GetContext();
                    Interlocked.Increment(ref Requests);
                    string body;
                    using (StreamReader r = new StreamReader(c.Request.InputStream, Encoding.UTF8)) body = r.ReadToEnd();
                    int status;
                    string reply = Answer(Field(body, "username"), Field(body, "password"), Field(body, "old"), out status);
                    byte[] data = Encoding.UTF8.GetBytes(reply);
                    c.Response.StatusCode = status;
                    c.Response.ContentLength64 = data.Length;
                    c.Response.OutputStream.Write(data, 0, data.Length);
                    c.Response.Close();
                }
                catch (Exception)
                {
                }
            }
        }

        private static string Field(string json, string name)
        {
            Match m = Regex.Match(json, "\"" + name + "\":\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value : null;
        }

        private string Answer(string user, string password, string old, out int status)
        {
            status = 400;
            if (Down) { status = 503; return "test server is down"; }
            lock (m_accounts)
            {
                Account a;
                if (user == null || !m_accounts.TryGetValue(user, out a)) return "unknown test user";
                if (a.Disabled) return "test user disabled";
                if (a.Password != (old ?? password)) return "wrong test password";
                status = 200;
                if (old != null) { a.Password = password; return "changed on the test server"; }
                return "\n" + user + "\nTest User\n" + user + "@example.test\n" + a.Groups;
            }
        }

        public void Dispose()
        {
            try { m_listener.Close(); } catch (Exception) { }
        }
    }

    // Relays RADIUS requests to the real server and removes the Message-Authenticator
    // from the replies, like an older server or an attacker on the path.
    class RadiusRelay : IDisposable
    {
        private readonly UdpClient m_front = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        private readonly string m_host;
        private readonly int m_port;
        private readonly byte[] m_secret;
        public volatile bool Strip = true;
        public volatile bool RequestWasSigned;

        public RadiusRelay(string host, int port, string secret)
        {
            m_host = host;
            m_port = port;
            m_secret = Encoding.UTF8.GetBytes(secret);
            Thread t = new Thread(Loop);
            t.IsBackground = true;
            t.Start();
        }

        public int Port { get { return ((IPEndPoint)m_front.Client.LocalEndPoint).Port; } }

        private volatile bool m_closed;

        private void Loop()
        {
            while (!m_closed)
            {
                try
                {
                    IPEndPoint from = new IPEndPoint(IPAddress.Any, 0);
                    byte[] request = m_front.Receive(ref from);
                    RequestWasSigned = Attributes(request).Any(a => a[0] == 80);
                    byte[] reply;
                    using (UdpClient back = new UdpClient(m_host, m_port))
                    {
                        back.Client.ReceiveTimeout = 5000;
                        back.Send(request, request.Length);
                        IPEndPoint any = new IPEndPoint(IPAddress.Any, 0);
                        reply = back.Receive(ref any);
                    }
                    if (Strip) reply = WithoutAuthenticator(request, reply);
                    m_front.Send(reply, reply.Length, from);
                }
                catch (ObjectDisposedException) { return; }
                catch (Exception) { }
            }
        }

        private static List<byte[]> Attributes(byte[] p)
        {
            List<byte[]> list = new List<byte[]>();
            int end = (p[2] << 8) | p[3];
            for (int i = 20; i + 1 < end && p[i + 1] >= 2; i += p[i + 1])
                list.Add(p.Skip(i).Take(p[i + 1]).ToArray());
            return list;
        }

        private byte[] WithoutAuthenticator(byte[] request, byte[] reply)
        {
            List<byte> p = new List<byte>(reply.Take(4));
            p.AddRange(request.Skip(4).Take(16));
            foreach (byte[] a in Attributes(reply).Where(a => a[0] != 80)) p.AddRange(a);
            p[2] = (byte)(p.Count >> 8);
            p[3] = (byte)p.Count;
            byte[] result = p.ToArray();
            using (MD5 md5 = MD5.Create())
                Buffer.BlockCopy(md5.ComputeHash(result.Concat(m_secret).ToArray()), 0, result, 4, 16);
            return result;
        }

        public void Dispose() { m_closed = true; m_front.Close(); }
    }
}
