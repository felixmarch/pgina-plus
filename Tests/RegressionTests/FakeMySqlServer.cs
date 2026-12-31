using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace pGina.RegressionTests
{
    /// <summary>
    /// Minimal MySQL protocol server for the tests: accepts any login and answers every
    /// SELECT with one row of two text columns, everything else with OK.
    /// </summary>
    class FakeMySqlServer : IDisposable
    {
        readonly TcpListener m_listener = new TcpListener(IPAddress.Loopback, 0);
        public readonly List<string> Queries = new List<string>();
        public string[] Row = { "alice", "value" };
        public int Port;
        public System.Security.Cryptography.X509Certificates.X509Certificate2 Certificate;  // offers TLS if set

        public FakeMySqlServer()
        {
            m_listener.Start();
            Port = ((IPEndPoint)m_listener.LocalEndpoint).Port;
            Thread t = new Thread(() =>
            {
                try
                {
                    while (true)
                    {
                        TcpClient c = m_listener.AcceptTcpClient();
                        Thread h = new Thread(() => { try { using (c) Serve(c.GetStream()); } catch { } });
                        h.IsBackground = true;
                        h.Start();
                    }
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        public void Dispose() { m_listener.Stop(); }

        void Serve(Stream s)
        {
            Session x = new Session(s);
            MemoryStream g = new MemoryStream();
            BinaryWriter w = new BinaryWriter(g);
            w.Write((byte)10);
            w.Write(Encoding.ASCII.GetBytes("8.0.36\0"));
            w.Write(1);
            w.Write(Encoding.ASCII.GetBytes("abcdefgh\0"));
            uint caps = 0x0001 | 0x0004 | 0x0008 | 0x0200 | 0x2000 | 0x8000 | 0x80000; // long password, long flag, connect db, 41, transactions, secure, plugin auth
            if (Certificate != null) caps |= 0x0800;
            w.Write((ushort)(caps & 0xffff));
            w.Write((byte)45);
            w.Write((ushort)2);
            w.Write((ushort)(caps >> 16));
            w.Write((byte)21);
            w.Write(new byte[10]);
            w.Write(Encoding.ASCII.GetBytes("ijklmnopqrst\0"));
            w.Write(Encoding.ASCII.GetBytes("mysql_native_password\0"));
            x.Send(g.ToArray());
            byte[] hello = x.Receive();
            if (Certificate != null && hello != null && hello.Length == 32)
            {
                var tls = new System.Net.Security.SslStream(s);
                tls.AuthenticateAsServer(Certificate, false, (System.Security.Authentication.SslProtocols)3072, false);
                x = new Session(tls) { Seq = x.Seq };
                x.Receive();
            }
            x.Ok(0);

            while (true)
            {
                x.Seq = 0;
                byte[] cmd = x.Receive();
                if (cmd == null || cmd[0] == 1) return;
                if (cmd[0] == 0x0e || cmd[0] == 2 || cmd[0] == 0x1f) { x.Ok(0); continue; }
                if (cmd[0] != 3) { x.Error(1064, "unsupported"); continue; }
                string q = Encoding.UTF8.GetString(cmd, 1, cmd.Length - 1);
                lock (Queries) Queries.Add(q);
                string u = q.TrimStart().ToUpperInvariant();
                if (u.StartsWith("FAIL")) { x.Error(1146, "no such table"); continue; }
                if (u.Contains("@@MAX_ALLOWED_PACKET")) { x.Rows(new[] { "67108864" }); continue; }
                if (u.Contains("@@")) { x.Rows(new[] { "8.0.36" }); continue; }
                if (u.StartsWith("SELECT")) { x.Rows(Row); continue; }
                x.Ok(1);
            }
        }

        class Session
        {
            readonly Stream s;
            public byte Seq;
            public Session(Stream s) { this.s = s; }

            public void Send(byte[] p)
            {
                byte[] all = new byte[p.Length + 4];
                all[0] = (byte)p.Length; all[1] = (byte)(p.Length >> 8); all[2] = (byte)(p.Length >> 16); all[3] = Seq++;
                Buffer.BlockCopy(p, 0, all, 4, p.Length);
                s.Write(all, 0, all.Length);
            }

            byte[] Read(int n)
            {
                byte[] b = new byte[n];
                for (int o = 0; o < n; )
                {
                    int r = s.Read(b, o, n - o);
                    if (r <= 0) return null;
                    o += r;
                }
                return b;
            }

            public byte[] Receive()
            {
                byte[] h = Read(4);
                if (h == null) return null;
                Seq = (byte)(h[3] + 1);
                return Read(h[0] | h[1] << 8 | h[2] << 16);
            }

            public void Ok(byte affected) { Send(new byte[] { 0, affected, 0, 2, 0, 0, 0 }); }

            public void Error(int code, string msg)
            {
                List<byte> b = new List<byte> { 0xff, (byte)code, (byte)(code >> 8) };
                b.AddRange(Encoding.ASCII.GetBytes("#42S02" + msg));
                Send(b.ToArray());
            }

            static void Str(List<byte> b, string v)
            {
                byte[] d = Encoding.UTF8.GetBytes(v);
                b.Add((byte)d.Length);
                b.AddRange(d);
            }

            public void Rows(string[] row)
            {
                Send(new[] { (byte)row.Length });
                for (int i = 0; i < row.Length; i++)
                {
                    List<byte> b = new List<byte>();
                    foreach (string v in new[] { "def", "db", "t", "t", "c" + i, "c" + i }) Str(b, v);
                    b.AddRange(new byte[] { 0x0c, 45, 0, 0xff, 0, 0, 0, 0xfd, 0, 0, 0, 0, 0 });
                    Send(b.ToArray());
                }
                byte[] eof = { 0xfe, 0, 0, 2, 0 };
                Send(eof);
                if (row.Length > 0 && row[0] != null)
                {
                    List<byte> r = new List<byte>();
                    foreach (string v in row) Str(r, v);
                    Send(r.ToArray());
                }
                Send(eof);
            }
        }
    }
}
