/*
	Copyright (c) 2011, pGina Team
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
using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.ServiceProcess;
using System.Text;
using System.Threading;

using pGina.Service.Impl;

using log4net;

namespace Service
{
    public partial class pGinaServiceHost : ServiceBase
    {
        private Thread m_serviceThread = null;
        private pGina.Service.Impl.ServiceThread m_serviceThreadObj = null;

        // Preshutdown support (ported from the pGina fork, disabled by default).
        // If the global setting "PreshutdownTimeoutMinutes" is > 0, the service registers for
        // the preshutdown notification (Vista and later) and delays the system shutdown while
        // plugins still have logoff work to do (e.g. pgSMB2 uploading a profile), at most for
        // the configured number of minutes.
        private const int SERVICE_CONTROL_PRESHUTDOWN = 0x0000000F;
        private bool m_preshutdownEnabled = false;
        private int m_preshutdownMinutes = 0;
        private int m_preshutdownHandled = 0;
        private Abstractions.WindowsApi.pInvokes.structenums.SERVICE_STATUS m_serviceStatus;

        public pGinaServiceHost()
        {
            InitializeComponent();

            try
            {
                EnablePreshutdown();
            }
            catch (Exception e)
            {
                m_preshutdownEnabled = false;
                EventLog.WriteEntry("pGina", string.Format("Unable to enable the preshutdown notification: {0}", e), EventLogEntryType.Warning);
            }
        }

        private void EnablePreshutdown()
        {
            if (!Abstractions.Windows.OsInfo.IsVistaOrLater())
                return;

            dynamic settings = new pGina.Shared.Settings.pGinaDynamicSettings();
            int minutes = settings.GetSetting("PreshutdownTimeoutMinutes", 0);
            if (minutes <= 0)
                return;

            FieldInfo fi = typeof(ServiceBase).GetField("acceptedCommands", BindingFlags.Instance | BindingFlags.NonPublic);
            if (fi == null)
            {
                EventLog.WriteEntry("pGina", "Unable to enable the preshutdown notification: unsupported .NET runtime", EventLogEntryType.Warning);
                return;
            }

            int accepted = (int)fi.GetValue(this) | (int)Abstractions.WindowsApi.pInvokes.structenums.ServiceAccept.SERVICE_ACCEPT_PRESHUTDOWN;

            using (ServiceController sc = new ServiceController(this.ServiceName))
            {
                m_serviceStatus.serviceType = (int)sc.ServiceType;
                m_serviceStatus.controlsAccepted = accepted;
                m_serviceStatus.serviceSpecificExitCode = 0;
                m_serviceStatus.win32ExitCode = 0;

                // Tell the SCM how long we may need (plus one minute for the service stop itself)
                if (!Abstractions.WindowsApi.pInvokes.SetPreshutdownTimeout(sc.ServiceHandle, new TimeSpan(0, minutes + 1, 0)))
                {
                    EventLog.WriteEntry("pGina", "Unable to set the preshutdown timeout, the preshutdown notification is not used", EventLogEntryType.Warning);
                    return;
                }
            }

            fi.SetValue(this, accepted);
            m_preshutdownMinutes = minutes;
            m_preshutdownEnabled = true;
        }

        protected override void OnStart(string[] args)
        {
            try
            {
                m_serviceThreadObj = new pGina.Service.Impl.ServiceThread();
                m_serviceThread = new Thread(new ThreadStart(m_serviceThreadObj.Start));
                m_serviceThread.Start();
            }
            catch (Exception e)
            {
                EventLog.WriteEntry("pGina", e.ToString(), EventLogEntryType.Error);
                throw;
            }
        }

        protected override void OnStop()
        {
            WaitForServiceInit();
            m_serviceThreadObj.Stop();
        }

        protected override void OnSessionChange(SessionChangeDescription changeDescription)
        {
            base.OnSessionChange(changeDescription);
            WaitForServiceInit();
            m_serviceThreadObj.SessionChange(changeDescription);
        }

        protected override void OnCustomCommand(int command)
        {
            if (m_preshutdownEnabled && command == SERVICE_CONTROL_PRESHUTDOWN)
            {
                // only handle the first preshutdown notification
                if (Interlocked.Exchange(ref m_preshutdownHandled, 1) == 0)
                {
                    Thread preshutdown = new Thread(HandlePreshutdown);
                    preshutdown.IsBackground = true;
                    preshutdown.Start();
                }
                return;
            }

            base.OnCustomCommand(command);
        }

        private void HandlePreshutdown()
        {
            ILog logger = LogManager.GetLogger("pGina.Service.Preshutdown");
            try
            {
                logger.Info("Preshutdown event received");
                WaitForServiceInit();

                DateTime end = DateTime.Now.AddMinutes(m_preshutdownMinutes);
                while (DateTime.Now < end && m_serviceThreadObj.LogoffWorkPending())
                {
                    Abstractions.WindowsApi.pInvokes.ShutdownPending(this.ServiceHandle, ref m_serviceStatus, new TimeSpan(0, 0, 30));
                    Thread.Sleep(1000);
                }
                if (DateTime.Now >= end)
                    logger.WarnFormat("Preshutdown: plugins still busy after {0} minutes, stopping anyway", m_preshutdownMinutes);
                else
                    logger.Info("Preshutdown: no more plugin work pending");

                Abstractions.WindowsApi.pInvokes.ShutdownPending(this.ServiceHandle, ref m_serviceStatus, new TimeSpan(0, 0, 30));
                OnStop();
            }
            catch (Exception e)
            {
                logger.ErrorFormat("Preshutdown error: {0}", e);
            }
            finally
            {
                Abstractions.WindowsApi.pInvokes.SetServiceStopped(this.ServiceHandle, ref m_serviceStatus);
            }
        }

        private void WaitForServiceInit()
        {
            lock (this)
            {
                // If we are still initializing, wait
                if (m_serviceThread.IsAlive)
                    m_serviceThread.Join();
            }
        }
    }
}
