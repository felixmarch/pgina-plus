using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace pGina.IntegrationTests
{
    class LogonResult
    {
        public bool Success;
        public string Message = "";
        public string Username = "";
        public string Domain = "";
        public string Password = "";
    }

    // Client of the pGina service pipe.  Sends the same messages as the credential
    // provider (see pGina\src\Core\Messages and Abstractions\Pipes\PipeMessage.cs).
    static class PipeClient
    {
        public const string PipeName = "pGinaPipe";
        public const byte ReasonLogin = 0, ReasonUnlock = 1, ReasonCredUI = 2;
        public const int DefaultSession = 42;
        public static int TimeoutSeconds = 120;

        private const byte Hello = 1, Disconnect = 2, Ack = 3, LoginRequest = 5, LoginResponse = 6,
            LabelRequest = 7, LabelResponse = 8, UserInfoRequest = 10, UserInfoResponse = 11,
            ChangeRequest = 12, ChangeResponse = 13;

        public static LogonResult Login(string user, string password, byte reason = ReasonLogin, int session = DefaultSession)
        {
            Dictionary<string, object> m = Message(LoginRequest);
            m["Username"] = user;
            m["Password"] = password;
            m["Domain"] = "";
            m["Session"] = session;
            m["Reason"] = reason;
            return Result(Exchange(m, LoginResponse, TimeoutSeconds));
        }

        public static LogonResult ChangePassword(string user, string oldPassword, string newPassword)
        {
            Dictionary<string, object> m = Message(ChangeRequest);
            m["Username"] = user;
            m["Domain"] = "";
            m["OldPassword"] = oldPassword;
            m["NewPassword"] = newPassword;
            return Result(Exchange(m, ChangeResponse, TimeoutSeconds));
        }

        public static string Motd()
        {
            Dictionary<string, object> m = Message(LabelRequest);
            m["Name"] = "MOTD";
            return Text(Exchange(m, LabelResponse, 30), "Text");
        }

        // Original user name of the last logon request for a session.
        public static string SessionUser(int session)
        {
            Dictionary<string, object> m = Message(UserInfoRequest);
            m["SessionID"] = session;
            return Text(Exchange(m, UserInfoResponse, 30), "OriginalUsername");
        }

        public static bool Ping()
        {
            try
            {
                Exchange(Message(Hello), Hello, 10);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static Dictionary<string, object> Message(byte type)
        {
            Dictionary<string, object> m = new Dictionary<string, object>();
            m["MessageType"] = type;
            return m;
        }

        private static string Text(Dictionary<string, object> m, string key)
        {
            object v;
            return m.TryGetValue(key, out v) && v != null ? v.ToString() : "";
        }

        private static LogonResult Result(Dictionary<string, object> m)
        {
            return new LogonResult
            {
                Success = (bool)m["Result"],
                Message = Text(m, "Message"),
                Username = Text(m, "Username"),
                Domain = Text(m, "Domain"),
                Password = Text(m, "Password")
            };
        }

        private static Dictionary<string, object> Exchange(Dictionary<string, object> request, byte expected, int timeout)
        {
            Dictionary<string, object> reply = null;
            Exception error = null;
            NamedPipeClientStream pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut,
                PipeOptions.WriteThrough, TokenImpersonationLevel.None, HandleInheritability.None);
            Thread worker = new Thread(delegate()
            {
                try
                {
                    pipe.Connect(5000);
                    BinaryReader reader = new BinaryReader(pipe, Encoding.Unicode);
                    BinaryWriter writer = new BinaryWriter(pipe, Encoding.Unicode);
                    Send(reader, writer, Message(Hello), Hello);
                    reply = Send(reader, writer, request, expected);
                    Send(reader, writer, Message(Disconnect), Ack);
                }
                catch (Exception e)
                {
                    error = e;
                }
            });
            worker.IsBackground = true;
            worker.Start();
            try
            {
                if (!worker.Join(TimeSpan.FromSeconds(timeout)))
                    throw new TimeoutException("The pGina service didn't answer within " + timeout + " s.");
                if (error != null)
                    throw new IOException("Communication with the pGina service failed: " + error.Message, error);
                return reply;
            }
            finally
            {
                pipe.Dispose();
            }
        }

        private static Dictionary<string, object> Send(BinaryReader reader, BinaryWriter writer, Dictionary<string, object> m, byte expected)
        {
            byte[] data = Encode(m);
            writer.Write(data.Length);
            writer.Write(data);
            writer.Flush();
            int length = reader.ReadInt32();
            if (length <= 0 || length > 16 * 1024 * 1024)
                throw new InvalidDataException("Invalid message length " + length);
            Dictionary<string, object> reply = Decode(reader.ReadBytes(length));
            if ((byte)reply["MessageType"] != expected)
                throw new InvalidDataException(string.Format("Expected message type {0}, got {1}", expected, reply["MessageType"]));
            return reply;
        }

        private static byte[] Encode(Dictionary<string, object> m)
        {
            MemoryStream s = new MemoryStream();
            BinaryWriter w = new BinaryWriter(s, Encoding.Unicode);
            w.Write((byte)1);
            foreach (KeyValuePair<string, object> kv in m)
            {
                w.Write(kv.Key);
                if (kv.Value == null) w.Write((byte)4);
                else if (kv.Value is byte) { w.Write((byte)0); w.Write((byte)kv.Value); }
                else if (kv.Value is int) { w.Write((byte)1); w.Write((int)kv.Value); }
                else if (kv.Value is bool) { w.Write((byte)2); w.Write((bool)kv.Value); }
                else { w.Write((byte)3); w.Write(kv.Value.ToString()); }
            }
            w.Flush();
            return s.ToArray();
        }

        private static Dictionary<string, object> Decode(byte[] data)
        {
            MemoryStream s = new MemoryStream(data);
            BinaryReader r = new BinaryReader(s, Encoding.Unicode);
            if (r.ReadByte() != 1) throw new InvalidDataException("Unknown message format");
            Dictionary<string, object> m = new Dictionary<string, object>();
            while (s.Position < s.Length)
            {
                string key = r.ReadString();
                switch (r.ReadByte())
                {
                    case 0: m[key] = r.ReadByte(); break;
                    case 1: m[key] = r.ReadInt32(); break;
                    case 2: m[key] = r.ReadBoolean(); break;
                    case 3: m[key] = r.ReadString(); break;
                    case 4: m[key] = null; break;
                    default: throw new InvalidDataException("Unknown data type of " + key);
                }
            }
            return m;
        }
    }
}
