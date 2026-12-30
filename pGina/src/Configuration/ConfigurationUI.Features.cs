using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

using pGina.Core;
using pGina.Shared.Settings;

namespace pGina.Configuration
{
    /// <summary>
    /// "Security &amp; Maintenance" tab of the configuration UI with the optional features
    /// of pGina Plus 1.1.0.  All of them are disabled by default.
    /// </summary>
    public partial class ConfigurationUI
    {
        private TabPage m_featuresTab = null;
        private CheckBox m_tlsCb, m_offlineCb, m_auditCb, m_rotationCb, m_restartCb;
        private NumericUpDown m_offlineDaysNud, m_rotationSizeNud, m_rotationFilesNud, m_restartDelayNud;
        private Label m_offlineCountLbl;
        private Button m_offlineClearBtn;

        private void InitFeaturesTab()
        {
            m_featuresTab = new TabPage("Security && Maintenance");
            m_featuresTab.Name = "m_featuresTab";
            m_featuresTab.Padding = new Padding(6);

            FlowLayoutPanel panel = new FlowLayoutPanel();
            panel.Dock = DockStyle.Fill;
            panel.FlowDirection = FlowDirection.TopDown;
            panel.WrapContents = false;
            panel.AutoScroll = true;

            // ---- Security ----
            TableLayoutPanel security = AddGroup(panel, "Security (all options are disabled by default)");
            m_tlsCb = NewCheckBox("Let Windows choose the TLS version for all plugins (TLS 1.2 / 1.3)");
            m_auditCb = NewCheckBox("Write audit events for logons to the Windows event log (Application, source \"pGinaAudit\")");
            m_offlineCb = NewCheckBox("Allow offline logon with cached credentials while the authentication server is unreachable");
            m_offlineDaysNud = NewNumber(1, 3650);
            m_offlineCountLbl = NewInlineLabel("");
            m_offlineClearBtn = NewButton("Delete cached credentials", ClearOfflineCache);
            security.Controls.Add(m_tlsCb);
            security.Controls.Add(m_auditCb);
            security.Controls.Add(m_offlineCb);
            security.Controls.Add(NewRow(NewInlineLabel("Cached credentials expire after"), m_offlineDaysNud, NewInlineLabel("day(s)")));
            security.Controls.Add(NewRow(m_offlineCountLbl, m_offlineClearBtn));
            Link(m_offlineCb, m_offlineDaysNud);

            // ---- Operations ----
            TableLayoutPanel ops = AddGroup(panel, "Operations (all options are disabled by default)");
            m_rotationCb = NewCheckBox("Rotate the log files");
            m_rotationSizeNud = NewNumber(1, 10240);
            m_rotationFilesNud = NewNumber(1, 100);
            m_restartCb = NewCheckBox("Restart the pGina service automatically after a crash");
            m_restartDelayNud = NewNumber(1, 3600);
            ops.Controls.Add(m_rotationCb);
            ops.Controls.Add(NewRow(NewInlineLabel("Start a new file at"), m_rotationSizeNud, NewInlineLabel("MB and keep"), m_rotationFilesNud, NewInlineLabel("old file(s)")));
            ops.Controls.Add(m_restartCb);
            ops.Controls.Add(NewRow(NewInlineLabel("Wait"), m_restartDelayNud, NewInlineLabel("second(s) before the restart")));
            Link(m_rotationCb, m_rotationSizeNud, m_rotationFilesNud);
            Link(m_restartCb, m_restartDelayNud);

            // ---- Maintenance ----
            TableLayoutPanel tools = AddGroup(panel, "Maintenance");
            FlowLayoutPanel row = NewRow(
                NewButton("Check configuration...", ShowHealthCheck),
                NewButton("Export configuration...", ExportConfiguration),
                NewButton("Import configuration...", ImportConfiguration));
            row.Margin = new Padding(3);
            tools.Controls.Add(row);
            tools.Controls.Add(NewNote("The check looks for risky or incomplete settings and changes nothing. " +
                "An exported configuration can be imported on other computers, also during a silent installation."));

            panel.Controls.Add(NewNote("Restart the pGina service after changing these options."));

            m_featuresTab.Controls.Add(panel);
            int index = m_tabs.TabPages.IndexOf(m_simTab);
            if (index >= 0 && m_tabs.IsHandleCreated)
                m_tabs.TabPages.Insert(index, m_featuresTab);
            else if (index >= 0)
            {
                // TabPages.Insert drops the page while the control has no handle yet
                List<TabPage> later = m_tabs.TabPages.Cast<TabPage>().Skip(index).ToList();
                foreach (TabPage p in later) m_tabs.TabPages.Remove(p);
                m_tabs.TabPages.Add(m_featuresTab);
                m_tabs.TabPages.AddRange(later.ToArray());
            }
            else
                m_tabs.TabPages.Add(m_featuresTab);
        }

        private static TableLayoutPanel AddGroup(Control parent, string title)
        {
            GroupBox g = NewGroup(title);
            TableLayoutPanel t = NewTable(1);
            g.Controls.Add(t);
            parent.Controls.Add(g);
            return t;
        }

        private static NumericUpDown NewNumber(int min, int max)
        {
            return new NumericUpDown { Minimum = min, Maximum = max, Width = 70 };
        }

        private static Label NewInlineLabel(string text)
        {
            return new Label { Text = text, AutoSize = true, Margin = new Padding(3, 6, 3, 3) };
        }

        private static Label NewNote(string text)
        {
            return new Label { Text = text, AutoSize = true, MaximumSize = new Size(620, 0), Margin = new Padding(6) };
        }

        private static Button NewButton(string text, Action click)
        {
            Button b = new Button { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(4, 2, 4, 2) };
            b.Click += delegate { click(); };
            return b;
        }

        private static FlowLayoutPanel NewRow(params Control[] controls)
        {
            FlowLayoutPanel p = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(20, 0, 0, 3) };
            p.Controls.AddRange(controls);
            return p;
        }

        private static void Link(CheckBox cb, params Control[] controls)
        {
            cb.CheckedChanged += delegate { foreach (Control c in controls) c.Enabled = cb.Checked; };
            foreach (Control c in controls) c.Enabled = cb.Checked;
        }

        private static void SetNumber(NumericUpDown nud, string setting, int def)
        {
            int value;
            if (!int.TryParse(GetStringSetting(setting, def.ToString()), out value))
                value = def;
            nud.Value = Math.Max(nud.Minimum, Math.Min(nud.Maximum, value));
        }

        private void LoadFeatureSettings()
        {
            if (m_featuresTab == null)
                return;
            m_tlsCb.Checked = GetBoolSetting(TlsPolicy.SettingName, false);
            m_auditCb.Checked = AuditLog.Enabled;
            m_offlineCb.Checked = OfflineLogonCache.Enabled;
            SetNumber(m_offlineDaysNud, "OfflineLogonDays", 14);
            m_rotationCb.Checked = GetBoolSetting("LogRotation", false);
            SetNumber(m_rotationSizeNud, "LogRotationMaxSizeMB", 10);
            SetNumber(m_rotationFilesNud, "LogRotationMaxFiles", 5);
            m_restartCb.Checked = ServiceRecovery.Enabled;
            SetNumber(m_restartDelayNud, "ServiceAutoRestartDelaySeconds", 10);
            UpdateOfflineCount();
        }

        private void SaveFeatureSettings()
        {
            if (m_featuresTab == null)
                return;

            bool offlineBefore = OfflineLogonCache.Enabled;
            bool restartBefore = ServiceRecovery.Enabled;
            string delayBefore = GetStringSetting("ServiceAutoRestartDelaySeconds", "10");

            pGinaDynamicSettings s = (pGinaDynamicSettings)Settings.s_settings;
            s.SetSetting(TlsPolicy.SettingName, m_tlsCb.Checked);
            s.SetSetting("AuditEvents", m_auditCb.Checked);
            s.SetSetting("OfflineLogon", m_offlineCb.Checked);
            s.SetSetting("OfflineLogonDays", (int)m_offlineDaysNud.Value);
            s.SetSetting("LogRotation", m_rotationCb.Checked);
            s.SetSetting("LogRotationMaxSizeMB", (int)m_rotationSizeNud.Value);
            s.SetSetting("LogRotationMaxFiles", (int)m_rotationFilesNud.Value);
            s.SetSetting("ServiceAutoRestart", m_restartCb.Checked);
            s.SetSetting("ServiceAutoRestartDelaySeconds", (int)m_restartDelayNud.Value);

            // apply TLS to this process too, so that tests in plugin dialogs use it
            if (m_tlsCb.Checked && !TlsPolicy.Enabled)
            {
                try { TlsPolicy.Apply(); }
                catch (Exception e) { m_logger.ErrorFormat("Unable to enable modern TLS: {0}", e.Message); }
            }

            if (offlineBefore && !m_offlineCb.Checked && OfflineLogonCache.Count > 0)
            {
                try { OfflineLogonCache.Clear(); }
                catch (Exception e) { ShowError("Unable to delete the cached credentials", e); }
                UpdateOfflineCount();
            }

            // Only touch the recovery actions of Windows when the option is in use,
            // so that actions configured by hand stay untouched.
            bool delayChanged = delayBefore != ((int)m_restartDelayNud.Value).ToString();
            if ((m_restartCb.Checked && (!restartBefore || delayChanged)) || (restartBefore && !m_restartCb.Checked))
            {
                if (!ServiceRecovery.Configure(m_restartCb.Checked) && m_pGinaServiceController != null)
                    MessageBox.Show(this, "Windows refused to change the recovery actions of the pGina service. See the log for details.",
                        "Warning", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void UpdateOfflineCount()
        {
            int count = OfflineLogonCache.Count;
            m_offlineCountLbl.Text = string.Format("{0} user(s) cached", count);
            m_offlineClearBtn.Enabled = count > 0;
        }

        private void ClearOfflineCache()
        {
            if (MessageBox.Show(this, "Delete the cached credentials of all users? They have to log on once while the server is reachable before they can log on offline again.",
                "Offline logon", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
            try { OfflineLogonCache.Clear(); }
            catch (Exception e) { ShowError("Unable to delete the cached credentials", e); }
            UpdateOfflineCount();
        }

        private void ShowError(string title, Exception e)
        {
            m_logger.ErrorFormat("{0}: {1}", title, e);
            MessageBox.Show(this, e.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        private bool ConfirmSave(string action)
        {
            if (MessageBox.Show(this, action + " uses the saved settings. Save all pending changes now and continue?",
                action, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
                return false;
            SaveSettings();
            return true;
        }

        // ------------------------------------------------------------------ health check

        private void ShowHealthCheck()
        {
            if (!ConfirmSave("The configuration check"))
                return;
            try
            {
                List<HealthFinding> findings;
                Cursor = Cursors.WaitCursor;
                try { findings = HealthCheck.Run(); }
                finally { Cursor = Cursors.Default; }
                using (Form dlg = HealthCheckDialog.Create(findings))
                    dlg.ShowDialog(this);
            }
            catch (Exception e)
            {
                ShowError("Configuration check failed", e);
            }
        }

        // ------------------------------------------------------------------ export / import

        private const string ConfigFilter = "pGina configuration (*.xml)|*.xml|All files (*.*)|*.*";

        private static string Describe(string action, ConfigurationTransferResult r)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendFormat("{0} {1} setting(s), {2} of them secret.", action, r.Settings, r.Secrets);
            if (r.Skipped.Count > 0)
            {
                sb.AppendLine().AppendLine().AppendLine("Left out:");
                foreach (string s in r.Skipped.Take(15))
                    sb.AppendLine("  " + s.TrimStart('\\'));
                if (r.Skipped.Count > 15)
                    sb.AppendFormat("  ... and {0} more (see the log)", r.Skipped.Count - 15);
            }
            return sb.ToString();
        }

        private void ExportConfiguration()
        {
            if (!ConfirmSave("The export"))
                return;
            string file;
            using (SaveFileDialog dlg = new SaveFileDialog { Filter = ConfigFilter, FileName = "pgina-config.xml", DefaultExt = "xml" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK)
                    return;
                file = dlg.FileName;
            }
            string passphrase = AskPassphrase(true);
            if (passphrase == null)
                return;
            try
            {
                ConfigurationTransferResult r = ConfigurationTransfer.Export(file, passphrase);
                foreach (string s in r.Skipped) m_logger.InfoFormat("Export skipped {0}", s);
                MessageBox.Show(this, Describe("Exported", r), "Export configuration", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception e)
            {
                ShowError("Export failed", e);
            }
        }

        private void ImportConfiguration()
        {
            string file;
            using (OpenFileDialog dlg = new OpenFileDialog { Filter = ConfigFilter, CheckFileExists = true })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK)
                    return;
                file = dlg.FileName;
            }
            try
            {
                string passphrase = null;
                ConfigurationTransferResult preview = null;
                bool isProtected = ConfigurationTransfer.RequiresPassphrase(file);
                while (preview == null)
                {
                    if (isProtected)
                    {
                        passphrase = AskPassphrase(false);
                        if (passphrase == null)
                            return;
                    }
                    try
                    {
                        preview = ConfigurationTransfer.Validate(file, passphrase);
                    }
                    catch (System.Security.Cryptography.CryptographicException e)
                    {
                        if (!isProtected) throw;
                        MessageBox.Show(this, e.Message, "Import configuration", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }

                if (MessageBox.Show(this, string.Format("Import {0} setting(s), {1} of them secret?\n\n" +
                    "They replace the current values, and unsaved changes in this window are discarded. " +
                    "The configuration tool then restarts. Only import files you trust.", preview.Settings, preview.Secrets),
                    "Import configuration", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK)
                    return;

                ConfigurationTransferResult r = ConfigurationTransfer.Import(file, passphrase);
                MessageBox.Show(this, Describe("Imported", r) + "\n\nRestart the pGina service to apply the settings.",
                    "Import configuration", MessageBoxButtons.OK, MessageBoxIcon.Information);
                // the open window and the loaded plugins still hold the old values
                // (Application.Restart would be cancelled by the log window)
                System.Diagnostics.Process.Start(Application.ExecutablePath);
                this.Close();
            }
            catch (Exception e)
            {
                ShowError("Import failed", e);
            }
        }

        /// <summary>
        /// Returns null if cancelled, "" if the secrets shall be left out.
        /// </summary>
        private string AskPassphrase(bool export)
        {
            using (Form dlg = new Form())
            {
                dlg.Text = export ? "Protect secrets" : "Passphrase required";
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.MinimizeBox = dlg.MaximizeBox = false;
                dlg.ShowInTaskbar = false;
                dlg.AutoSize = true;
                dlg.AutoSizeMode = AutoSizeMode.GrowAndShrink;
                dlg.Padding = new Padding(10);

                FlowLayoutPanel p = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Dock = DockStyle.Fill };
                Label info = new Label { AutoSize = true, MaximumSize = new Size(380, 0), Margin = new Padding(3, 3, 3, 10) };
                info.Text = export
                    ? string.Format("Enter a passphrase of at least {0} characters to include stored passwords and other secrets in encrypted form. " +
                        "The passphrase also protects the file against changes.\n\nLeave it empty to export without secrets.", ConfigurationTransfer.MinimumPassphraseLength)
                    : "This configuration file is protected. Enter the passphrase that was used for the export.";
                TextBox first = new TextBox { Width = 380, UseSystemPasswordChar = true };
                TextBox second = new TextBox { Width = 380, UseSystemPasswordChar = true };
                p.Controls.Add(info);
                p.Controls.Add(new Label { Text = "Passphrase:", AutoSize = true });
                p.Controls.Add(first);
                if (export)
                {
                    p.Controls.Add(new Label { Text = "Repeat passphrase:", AutoSize = true });
                    p.Controls.Add(second);
                }

                Button ok = new Button { Text = "OK", AutoSize = true };
                Button cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
                ok.Click += delegate
                {
                    string error = null;
                    if (export && first.Text.Length > 0 && first.Text.Length < ConfigurationTransfer.MinimumPassphraseLength)
                        error = string.Format("The passphrase must have at least {0} characters.", ConfigurationTransfer.MinimumPassphraseLength);
                    else if (export && first.Text != second.Text)
                        error = "The passphrases don't match.";
                    else if (!export && first.Text.Length == 0)
                        error = "Enter the passphrase.";
                    if (error != null)
                        MessageBox.Show(dlg, error, dlg.Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    else
                        dlg.DialogResult = DialogResult.OK;
                };
                FlowLayoutPanel buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Anchor = AnchorStyles.Right };
                buttons.Controls.Add(cancel);
                buttons.Controls.Add(ok);
                p.Controls.Add(buttons);
                dlg.Controls.Add(p);
                dlg.AcceptButton = ok;
                dlg.CancelButton = cancel;

                return dlg.ShowDialog(this) == DialogResult.OK ? first.Text : null;
            }
        }
    }

    internal static class HealthCheckDialog
    {
        public static Form Create(List<HealthFinding> findings)
        {
            Form dlg = new Form();
            dlg.Text = "Configuration check";
            dlg.StartPosition = FormStartPosition.CenterParent;
            dlg.Size = new Size(820, 480);
            dlg.MinimizeBox = false;
            dlg.ShowInTaskbar = false;

            Label summary = new Label { Dock = DockStyle.Top, AutoSize = false, Height = 34, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(8, 0, 0, 0) };
            summary.Text = findings.Count == 0 ? "No problems found." :
                string.Format("{0} error(s), {1} warning(s), {2} note(s). The check doesn't change any setting.",
                    findings.Count(f => f.Severity == HealthSeverity.Error),
                    findings.Count(f => f.Severity == HealthSeverity.Warning),
                    findings.Count(f => f.Severity == HealthSeverity.Info));

            DataGridView grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells,
                BackgroundColor = SystemColors.Window,
                BorderStyle = BorderStyle.None
            };
            grid.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            grid.DefaultCellStyle.Alignment = DataGridViewContentAlignment.TopLeft;
            grid.Columns.Add("severity", "Severity");
            grid.Columns.Add("area", "Area");
            grid.Columns.Add("message", "Finding");
            grid.Columns[0].Width = 70;
            grid.Columns[1].Width = 130;
            grid.Columns[2].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            foreach (HealthFinding f in findings)
            {
                int i = grid.Rows.Add(f.Severity == HealthSeverity.Info ? "Note" : f.Severity.ToString(), f.Area, f.Message);
                grid.Rows[i].DefaultCellStyle.BackColor = f.Severity == HealthSeverity.Error ? Color.FromArgb(255, 215, 215) :
                    f.Severity == HealthSeverity.Warning ? Color.FromArgb(255, 243, 205) : Color.White;
                grid.Rows[i].DefaultCellStyle.ForeColor = Color.Black;
            }

            FlowLayoutPanel buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Padding = new Padding(6) };
            Button close = new Button { Text = "Close", DialogResult = DialogResult.OK, AutoSize = true };
            Button copy = new Button { Text = "Copy to clipboard", AutoSize = true, Enabled = findings.Count > 0 };
            copy.Click += delegate
            {
                try { Clipboard.SetText(string.Join(Environment.NewLine, findings.Select(f => f.ToString()).ToArray())); }
                catch (System.Runtime.InteropServices.ExternalException) { }
            };
            buttons.Controls.Add(close);
            buttons.Controls.Add(copy);

            dlg.Controls.Add(grid);
            dlg.Controls.Add(summary);
            dlg.Controls.Add(buttons);
            dlg.AcceptButton = close;
            dlg.CancelButton = close;
            return dlg;
        }
    }
}
