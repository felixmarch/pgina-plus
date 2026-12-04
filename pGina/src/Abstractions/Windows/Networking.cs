/*
	Copyright (c) 2017, pGina Team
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
using System.Net;
using System.Net.Sockets;
using System.Net.Mail;
using System.Diagnostics;
using System.IO;

using Abstractions.Logging;

namespace Abstractions.Windows
{
    /// <summary>
    /// Network helpers (NTP time query and e-mail notifications).
    /// Ported from the pGina fork (MutonUfoAI/pgina).
    /// </summary>
    public static class Networking
    {
        /// <summary>
        /// Optional provider for the path of the pGina log file. If set, the last lines of
        /// the log are appended to notification e-mails. pGina.Shared sets this when it
        /// initializes log4net, so Abstractions does not need to depend on log4net.
        /// </summary>
        public static Func<string> LogFileProvider { get; set; }

        /// <summary>
        /// get UTC ntp time
        /// based on http://stackoverflow.com/questions/1193955/how-to-query-an-ntp-server-using-c
        /// </summary>
        /// <param name="FQDN">server addresses, the first one that answers is used</param>
        /// <returns>DateTime, on error DateTime.MinValue</returns>
        public static DateTime GetNetworkTime(string[] FQDN)
        {
            DateTime RetVal = DateTime.MinValue;
            if (FQDN == null)
                return RetVal;

            //time server
            for (uint x = 0; x < FQDN.Length; x++)
            {
                if (String.IsNullOrEmpty(FQDN[x]))
                    continue;

                // NTP message size - 16 bytes of the digest (RFC 2030)
                Byte[] ntpData = new byte[48];

                //Setting the Leap Indicator, Version Number and Mode values
                ntpData[0] = 0x1B; //LI = 0 (no warning), VN = 3 (IPv4 only), Mode = 3 (Client Mode)

                try
                {
                    IPAddress address = Dns.GetHostEntry(FQDN[x]).AddressList.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
                    if (address == null)
                    {
                        LibraryLogging.Error("get ntp {0} error: no IPv4 address found", FQDN[x]);
                        continue;
                    }

                    //The UDP port number assigned to NTP is 123
                    IPEndPoint ipEndPoint = new IPEndPoint(address, 123);
                    //NTP uses UDP
                    using (Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                    {
                        socket.ReceiveTimeout = 3 * 1000;
                        socket.SendTimeout = 3 * 1000;

                        socket.Connect(ipEndPoint);

                        socket.Send(ntpData);
                        socket.Receive(ntpData);
                    }

                    //Offset to get to the "Transmit Timestamp" field (time at which the reply
                    //departed the server for the client, in 64-bit timestamp format."
                    const byte serverReplyTime = 40;

                    //Get the seconds part
                    UInt64 intPart = BitConverter.ToUInt32(ntpData, serverReplyTime);

                    //Get the seconds fraction
                    UInt64 fractPart = BitConverter.ToUInt32(ntpData, serverReplyTime + 4);

                    //Convert From big-endian to little-endian
                    intPart = SwapEndianness(intPart);
                    fractPart = SwapEndianness(fractPart);

                    UInt64 milliseconds = (intPart * 1000) + ((fractPart * 1000) / 0x100000000L);

                    //**UTC** time
                    RetVal = (new DateTime(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc)).AddMilliseconds((Int64)milliseconds);

                    break;
                }
                catch (Exception ex)
                {
                    LibraryLogging.Error("get ntp {0} error:{1}", FQDN[x], ex.Message);
                }
            }

            return RetVal;
        }

        // stackoverflow.com/a/3294698/162671
        internal static UInt32 SwapEndianness(UInt64 x)
        {
            return (UInt32)(((x & 0x000000ff) << 24) +
                           ((x & 0x0000ff00) << 8) +
                           ((x & 0x00ff0000) >> 8) +
                           ((x & 0xff000000) >> 24));
        }

        private static string GetEventLogTail(string logName, int lines)
        {
            StringBuilder ret = new StringBuilder();
            try
            {
                using (EventLog log = new EventLog(logName))
                {
                    int count = log.Entries.Count;
                    for (int x = Math.Max(0, count - lines); x < count; x++)
                    {
                        EventLogEntry e = log.Entries[x];
                        ret.AppendFormat("{0:yyyy-MM-dd HH:mm:ss} {1} {2} {3}\n", e.TimeGenerated, e.EntryType, (UInt16)e.InstanceId, e.Message);
                    }
                }
            }
            catch (Exception ex)
            {
                ret.AppendFormat("unable to read eventlog {0}: {1}\n", logName, ex.Message);
            }

            return ret.ToString();
        }

        private static string GetLogFileTail(int lines)
        {
            try
            {
                Func<string> provider = LogFileProvider;
                string logfile = (provider == null) ? null : provider();
                if (String.IsNullOrEmpty(logfile) || !File.Exists(logfile))
                    return "";

                // the log file is still in use by log4net
                using (FileStream fs = new FileStream(logfile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (StreamReader log = new StreamReader(fs, true))
                {
                    // read the last 50kbytes of the log
                    if (log.BaseStream.Length > 50 * 1024)
                        log.BaseStream.Seek(50 * 1024 * -1, SeekOrigin.End);

                    string[] lastlines = log.ReadToEnd().Split('\n');
                    int start = Math.Max(0, lastlines.Length - lines);
                    return String.Join("\n", lastlines, start, lastlines.Length - start);
                }
            }
            catch (Exception ex)
            {
                return String.Format("unable to read the pGina log: {0}", ex.Message);
            }
        }

        /// <summary>
        /// sends a mail including the last 60 system-Event and application-Event lines
        /// plus the last 175 pgina logfile lines.
        /// The SMTP server certificate is validated by the normal .NET rules.
        /// </summary>
        /// <param name="mailAddress">recipients</param>
        /// <param name="smtpAddress">smtp servers (host or host:port, default port 465)</param>
        /// <param name="username">smtp username or null</param>
        /// <param name="password">smtp password or null</param>
        /// <param name="subject"></param>
        /// <param name="body"></param>
        /// <param name="ssl">use SSL</param>
        /// <returns>true if the mail was delivered to all recipients</returns>
        public static Boolean email(string[] mailAddress, string[] smtpAddress, string username, string password, string subject, string body, bool ssl)
        {
            Boolean ret = false;

            #region input checks
            if (mailAddress == null || !mailAddress.Any(s => !String.IsNullOrEmpty(s)))
            {
                LibraryLogging.Error("can't send email: no mail address");
                return false;
            }
            if (smtpAddress == null || !smtpAddress.Any(s => !String.IsNullOrEmpty(s)))
            {
                LibraryLogging.Error("can't send email: no smtp server");
                return false;
            }
            if (String.IsNullOrEmpty(subject))
            {
                LibraryLogging.Error("can't send email: subject is empty");
            }
            #endregion

            // work on a copy, delivered recipients are removed from the list
            string[] recipients = mailAddress.Where(s => !String.IsNullOrEmpty(s)).ToArray();

            StringBuilder fullBody = new StringBuilder(body);
            fullBody.Append("\n\n====================Eventlog System====================\n");
            fullBody.Append(GetEventLogTail("System", 60));
            fullBody.Append("\n\n====================Eventlog Application===============\n");
            fullBody.Append(GetEventLogTail("Application", 60));
            string logTail = GetLogFileTail(175);
            if (!String.IsNullOrEmpty(logTail))
            {
                fullBody.Append("\n\n====================Pgina log==========================\n");
                fullBody.Append(logTail);
            }

            foreach (string smtpEntry in smtpAddress)
            {
                if (String.IsNullOrEmpty(smtpEntry))
                    continue;

                string[] parts = smtpEntry.Split(new char[] { ':' });
                string smtp = parts.First();
                int port = 465;
                if (parts.Length > 1)
                {
                    if (!Int32.TryParse(parts.Last(), out port))
                    {
                        LibraryLogging.Warn("unable to retrieve smtp port from {0}", smtpEntry);
                        continue;
                    }
                }

                try
                {
                    using (SmtpClient client = new SmtpClient(smtp, port))
                    {
                        client.EnableSsl = ssl;
                        client.Timeout = Convert.ToInt32(new TimeSpan(0, 0, 30).TotalMilliseconds);
                        if (!String.IsNullOrEmpty(username) && !String.IsNullOrEmpty(password))
                        {
                            client.Credentials = new NetworkCredential(username, password);
                        }

                        for (int y = 0; y < recipients.Length; y++)
                        {
                            if (recipients[y] == null)
                                continue;
                            try
                            {
                                using (MailMessage message = new MailMessage(recipients[y], recipients[y], subject, fullBody.ToString()))
                                {
                                    client.Send(message);
                                }
                                recipients[y] = null;
                            }
                            catch (Exception ex)
                            {
                                LibraryLogging.Warn("Failed to send message \"{0}\" to:{1} port:{2} Error:{3}", subject, smtp, port, ex.Message);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    LibraryLogging.Warn("Failed to use smtp server {0}:{1} Error:{2}", smtp, port, ex.Message);
                }

                if (recipients.All(k => string.IsNullOrEmpty(k)))
                {
                    ret = true;
                    break;
                }
            }

            return ret;
        }

        /// <summary>
        /// send a notification mail based on a settings dictionary containing
        /// notify_email, notify_smtp, notify_user, notify_pass, notify_cred and notify_ssl
        /// (as returned by pGina.Shared.Settings.pGinaDynamicSettings.GetSettings).
        /// Does nothing (returns false) if no recipient or smtp server is configured.
        /// </summary>
        /// <param name="settings"></param>
        /// <param name="username">login username, used if notify_cred is true</param>
        /// <param name="password">login password, used if notify_cred is true</param>
        /// <param name="subject"></param>
        /// <param name="body"></param>
        /// <returns></returns>
        public static Boolean sendMail(Dictionary<string, string> settings, string username, string password, string subject, string body)
        {
            if (settings == null)
                return false;

            string mailAddress = GetValue(settings, "notify_email");
            string smtpAddress = GetValue(settings, "notify_smtp");
            string user = GetValue(settings, "notify_user");
            string pass = GetValue(settings, "notify_pass");
            // note: the fork swapped these two settings
            bool ssl = ToBool(GetValue(settings, "notify_ssl"));
            bool cred = ToBool(GetValue(settings, "notify_cred"));

            if (String.IsNullOrEmpty(mailAddress.Trim()) || String.IsNullOrEmpty(smtpAddress.Trim()))
            {
                // notifications are not configured
                return false;
            }

            char[] sep = new char[] { ' ', ',', ';' };
            string[] mails = mailAddress.Split(sep, StringSplitOptions.RemoveEmptyEntries);
            string[] smtps = smtpAddress.Split(sep, StringSplitOptions.RemoveEmptyEntries);

            if (cred)
            {
                // use login credential first
                if (email(mails, smtps, username, password, subject, body, ssl))
                {
                    return true;
                }
            }

            return email(mails, smtps, user, pass, subject, body, ssl);
        }

        private static string GetValue(Dictionary<string, string> settings, string key)
        {
            string value;
            if (settings.TryGetValue(key, out value) && value != null)
                return value;
            return "";
        }

        private static bool ToBool(string value)
        {
            bool ret;
            if (Boolean.TryParse(value, out ret))
                return ret;
            int i;
            if (Int32.TryParse(value, out i))
                return i != 0;
            return false;
        }
    }
}
