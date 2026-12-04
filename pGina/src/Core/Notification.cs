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
using System.Threading;

using log4net;

using pGina.Shared.Settings;

namespace pGina.Core
{
    /// <summary>
    /// E-mail notification of service/plugin errors (feature ported from the pGina fork).
    ///
    /// Notifications are disabled unless both "notify_email" and "notify_smtp" are
    /// configured in the global pGina settings.  Mails are sent on a thread pool
    /// thread so that a slow or unreachable SMTP server never delays a logon.
    /// </summary>
    public static class Notification
    {
        private static ILog m_logger = LogManager.GetLogger("pGina.Core.Notification");

        /// <summary>
        /// The names of the global settings that are stored encrypted.
        /// </summary>
        public static readonly string[] EncryptedSettings = new string[] { "notify_pass" };

        /// <summary>
        /// true if e-mail notifications are configured
        /// </summary>
        public static bool Enabled
        {
            get
            {
                try
                {
                    string mail = Settings.Get.GetSetting("notify_email", "");
                    string smtp = Settings.Get.GetSetting("notify_smtp", "");
                    return !string.IsNullOrEmpty(mail.Trim()) && !string.IsNullOrEmpty(smtp.Trim());
                }
                catch
                {
                    return false;
                }
            }
        }

        /// <summary>
        /// Send an error notification asynchronously (if notifications are configured).
        /// </summary>
        public static void SendErrorMail(string subject, string body)
        {
            if (!Enabled)
                return;

            string fullSubject = string.Format("pGina: {0} on {1}", subject, Environment.MachineName);
            ThreadPool.QueueUserWorkItem(delegate(object state)
            {
                try
                {
                    Dictionary<string, string> settings = pGinaDynamicSettings.GetSettings(pGinaDynamicSettings.pGinaRoot, EncryptedSettings);
                    if (!Abstractions.Windows.Networking.sendMail(settings, null, null, fullSubject, body))
                    {
                        m_logger.WarnFormat("Unable to send notification mail \"{0}\"", fullSubject);
                    }
                }
                catch (Exception e)
                {
                    m_logger.ErrorFormat("Exception while sending notification mail: {0}", e.Message);
                }
            });
        }
    }
}
