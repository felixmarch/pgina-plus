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
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;

using pGina.Core;

namespace pGina.Configuration
{
    /// <summary>
    /// "Advanced" tab of the configuration UI with the settings of the features
    /// ported from the pGina fork (MutonUfoAI/pgina).  All of them are disabled by
    /// default, which keeps the behavior of the original pGina.
    ///
    /// The tab is built in code (instead of the designer) to keep the designer
    /// file of the original configuration UI untouched.
    /// </summary>
    public partial class ConfigurationUI
    {
        private TabPage m_advancedTab = null;
        private CheckBox m_lastUsernameCb = null;
        private CheckBox m_domainLogonCb = null;
        private CheckBox m_preferLocalCb = null;
        private CheckBox m_skipLocalCb = null;
        private NumericUpDown m_preshutdownNud = null;
        private TextBox m_notifyEmailTb = null;
        private TextBox m_notifySmtpTb = null;
        private TextBox m_notifyUserTb = null;
        private TextBox m_notifyPassTb = null;
        private CheckBox m_notifySslCb = null;
        private CheckBox m_notifyCredCb = null;
        private TextBox m_ntpServersTb = null;

        private void InitAdvancedTab()
        {
            m_advancedTab = new TabPage("Advanced");
            m_advancedTab.Name = "m_advancedTab";
            m_advancedTab.AutoScroll = true;
            m_advancedTab.Padding = new Padding(6);

            FlowLayoutPanel panel = new FlowLayoutPanel();
            panel.Dock = DockStyle.Fill;
            panel.FlowDirection = FlowDirection.TopDown;
            panel.WrapContents = false;
            panel.AutoScroll = true;

            // ---- Logon ----
            GroupBox logon = NewGroup("Logon (all options are disabled by default)");
            TableLayoutPanel logonTable = NewTable(1);
            m_lastUsernameCb = NewCheckBox("Display the last logged on user name in the logon screen (credential provider only)");
            m_domainLogonCb = NewCheckBox("Verify domain accounts against Active Directory without running the plugins");
            m_preferLocalCb = NewCheckBox("    ... but verify user names without a domain locally first (PreferLocalAuthentication)");
            m_skipLocalCb = NewCheckBox("Verify local accounts not created by pGina against the local SAM without running the plugins");
            m_domainLogonCb.CheckedChanged += delegate(object s, EventArgs e) { m_preferLocalCb.Enabled = m_domainLogonCb.Checked; };
            logonTable.Controls.Add(m_lastUsernameCb);
            logonTable.Controls.Add(m_domainLogonCb);
            logonTable.Controls.Add(m_preferLocalCb);
            logonTable.Controls.Add(m_skipLocalCb);
            logon.Controls.Add(logonTable);
            panel.Controls.Add(logon);

            // ---- Shutdown ----
            GroupBox shutdown = NewGroup("Shutdown");
            TableLayoutPanel shutdownTable = NewTable(2);
            m_preshutdownNud = new NumericUpDown();
            m_preshutdownNud.Minimum = 0;
            m_preshutdownNud.Maximum = 1440;
            m_preshutdownNud.Width = 70;
            shutdownTable.Controls.Add(NewLabel("Delay the shutdown while plugins finish their logoff work for at most (minutes, 0 = disabled, Vista and later, requires a service restart):"));
            shutdownTable.Controls.Add(m_preshutdownNud);
            shutdown.Controls.Add(shutdownTable);
            panel.Controls.Add(shutdown);

            // ---- Notification ----
            GroupBox notify = NewGroup("E-mail notification of errors (disabled while recipients or SMTP servers are empty)");
            TableLayoutPanel notifyTable = NewTable(2);
            m_notifyEmailTb = NewTextBox(false);
            m_notifySmtpTb = NewTextBox(false);
            m_notifyUserTb = NewTextBox(false);
            m_notifyPassTb = NewTextBox(true);
            m_notifySslCb = NewCheckBox("Use SSL");
            m_notifyCredCb = NewCheckBox("Try the credentials of the logging on user first");
            notifyTable.Controls.Add(NewLabel("Recipients (space separated):"));
            notifyTable.Controls.Add(m_notifyEmailTb);
            notifyTable.Controls.Add(NewLabel("SMTP servers (host[:port], default port 465):"));
            notifyTable.Controls.Add(m_notifySmtpTb);
            notifyTable.Controls.Add(NewLabel("SMTP username:"));
            notifyTable.Controls.Add(m_notifyUserTb);
            notifyTable.Controls.Add(NewLabel("SMTP password:"));
            notifyTable.Controls.Add(m_notifyPassTb);
            notifyTable.Controls.Add(m_notifySslCb);
            notifyTable.Controls.Add(m_notifyCredCb);
            notify.Controls.Add(notifyTable);
            panel.Controls.Add(notify);

            // ---- Time ----
            GroupBox time = NewGroup("Time");
            TableLayoutPanel timeTable = NewTable(2);
            m_ntpServersTb = NewTextBox(false);
            timeTable.Controls.Add(NewLabel("NTP servers used by plugins, e.g. pgSMB2 (space separated):"));
            timeTable.Controls.Add(m_ntpServersTb);
            time.Controls.Add(timeTable);
            panel.Controls.Add(time);

            m_advancedTab.Controls.Add(panel);

            InsertTabBefore(m_tabs, m_simTab, m_advancedTab);
        }

        /// <summary>
        /// Inserts a tab before another one, or appends it if that one is missing.
        /// </summary>
        private static void InsertTabBefore(TabControl tabs, TabPage next, TabPage page)
        {
            int index = tabs.TabPages.IndexOf(next);
            if (index >= 0 && tabs.IsHandleCreated)
                tabs.TabPages.Insert(index, page);
            else if (index >= 0)
            {
                // TabPages.Insert drops the page while the control has no handle yet
                List<TabPage> later = tabs.TabPages.Cast<TabPage>().Skip(index).ToList();
                foreach (TabPage p in later) tabs.TabPages.Remove(p);
                tabs.TabPages.Add(page);
                tabs.TabPages.AddRange(later.ToArray());
            }
            else
                tabs.TabPages.Add(page);
        }

        private static GroupBox NewGroup(string text)
        {
            GroupBox g = new GroupBox();
            g.Text = text;
            g.AutoSize = true;
            g.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            g.MinimumSize = new Size(640, 0);
            g.Padding = new Padding(6);
            return g;
        }

        private static TableLayoutPanel NewTable(int columns)
        {
            TableLayoutPanel t = new TableLayoutPanel();
            t.ColumnCount = columns;
            t.AutoSize = true;
            t.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            t.Dock = DockStyle.Fill;
            t.Location = new Point(6, 18);
            return t;
        }

        private static CheckBox NewCheckBox(string text)
        {
            CheckBox c = new CheckBox();
            c.Text = text;
            c.AutoSize = true;
            return c;
        }

        private static Label NewLabel(string text)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.MaximumSize = new Size(330, 0);
            l.Anchor = AnchorStyles.Left;
            return l;
        }

        private static TextBox NewTextBox(bool password)
        {
            TextBox t = new TextBox();
            t.Width = 290;
            t.UseSystemPasswordChar = password;
            return t;
        }

        private static bool GetBoolSetting(string name, bool def)
        {
            try
            {
                return Settings.Get.GetSetting(name, def);
            }
            catch
            {
                return def;
            }
        }

        private static string GetStringSetting(string name, string def)
        {
            try
            {
                return Settings.Get.GetSetting(name, def).ToString();
            }
            catch
            {
                return def;
            }
        }

        private void LoadAdvancedSettings()
        {
            if (m_advancedTab == null)
                return;

            m_lastUsernameCb.Checked = GetBoolSetting("LastUsernameEnable", false);
            m_domainLogonCb.Checked = GetBoolSetting("EnableDomainLogon", false);
            m_preferLocalCb.Checked = GetBoolSetting("PreferLocalAuthentication", false);
            m_preferLocalCb.Enabled = m_domainLogonCb.Checked;
            m_skipLocalCb.Checked = GetBoolSetting("SkipPluginsForLocalAccounts", false);

            int minutes = 0;
            try { minutes = Settings.Get.GetSetting("PreshutdownTimeoutMinutes", 0); }
            catch { minutes = 0; }
            m_preshutdownNud.Value = Math.Max(m_preshutdownNud.Minimum, Math.Min(m_preshutdownNud.Maximum, minutes));

            m_notifyEmailTb.Text = GetStringSetting("notify_email", "");
            m_notifySmtpTb.Text = GetStringSetting("notify_smtp", "");
            m_notifyUserTb.Text = GetStringSetting("notify_user", "");
            try
            {
                m_notifyPassTb.Text = Settings.s_settings.GetEncryptedSetting("notify_pass");
            }
            catch
            {
                m_notifyPassTb.Text = "";
            }
            m_notifySslCb.Checked = GetBoolSetting("notify_ssl", false);
            m_notifyCredCb.Checked = GetBoolSetting("notify_cred", false);

            try
            {
                string[] ntp = Settings.Get.ntpservers;
                m_ntpServersTb.Text = (ntp == null) ? "" : string.Join(" ", ntp.Where(s => !string.IsNullOrEmpty(s)));
            }
            catch
            {
                m_ntpServersTb.Text = "";
            }
        }

        private void SaveAdvancedSettings()
        {
            if (m_advancedTab == null)
                return;

            Settings.Get.LastUsernameEnable = m_lastUsernameCb.Checked;
            Settings.Get.EnableDomainLogon = m_domainLogonCb.Checked;
            Settings.Get.PreferLocalAuthentication = m_preferLocalCb.Checked;
            Settings.Get.SkipPluginsForLocalAccounts = m_skipLocalCb.Checked;
            Settings.Get.PreshutdownTimeoutMinutes = (int)m_preshutdownNud.Value;

            Settings.Get.notify_email = m_notifyEmailTb.Text.Trim();
            Settings.Get.notify_smtp = m_notifySmtpTb.Text.Trim();
            Settings.Get.notify_user = m_notifyUserTb.Text.Trim();
            Settings.s_settings.SetEncryptedSetting("notify_pass", m_notifyPassTb.Text);
            Settings.Get.notify_ssl = m_notifySslCb.Checked;
            Settings.Get.notify_cred = m_notifyCredCb.Checked;

            string[] ntp = m_ntpServersTb.Text.Split(new char[] { ' ', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
            if (ntp.Length == 0)
                ntp = new string[] { "" };
            Settings.Get.ntpservers = ntp;
        }
    }
}
