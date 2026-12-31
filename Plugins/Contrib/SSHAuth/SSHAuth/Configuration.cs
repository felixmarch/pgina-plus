using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace pGina.Plugin.SSHAuth
{
    public partial class Configuration : Form
    {
        public Configuration()
        {
            InitializeComponent();
            AddKeyboardInteractiveOnceCheck();
            SettingsToUi();
        }

        private CheckBox keyboardInteractiveOnceCheck;

        /// <summary>
        /// Inserts the option below the keyboard-interactive check box.
        /// </summary>
        private void AddKeyboardInteractiveOnceCheck()
        {
            int step = disablePasswordCheck.Top - keyboardInteractiveCheck.Top;
            int top = disablePasswordCheck.Top;
            this.ClientSize = new System.Drawing.Size(this.ClientSize.Width, this.ClientSize.Height + step);
            foreach (Control c in this.Controls)
            {
                if (c.Top >= top)
                {
                    c.Top += step;
                    c.TabIndex++;
                }
            }
            keyboardInteractiveOnceCheck = new CheckBox();
            keyboardInteractiveOnceCheck.AutoSize = true;
            keyboardInteractiveOnceCheck.Text = "Send the password only once (answer later prompts empty)";
            keyboardInteractiveOnceCheck.Location = new System.Drawing.Point(keyboardInteractiveCheck.Left + 18, top);
            keyboardInteractiveOnceCheck.TabIndex = keyboardInteractiveCheck.TabIndex + 1;
            keyboardInteractiveOnceCheck.Enabled = false;
            keyboardInteractiveCheck.CheckedChanged += delegate { keyboardInteractiveOnceCheck.Enabled = keyboardInteractiveCheck.Checked; };
            this.Controls.Add(keyboardInteractiveOnceCheck);
        }

        private void SettingsToUi()
        {
            this.hostText.Text = Settings.Store.Host;
            this.portText.Text = Settings.Store.Port;
            this.verifyHostKeyCheck.Checked = ReadBool("VerifyHostKey");
            this.fingerprintText.Text = Settings.Store.HostKeyFingerprint;
            this.knownHostsText.Text = Settings.Store.KnownHostsFile;
            this.keyboardInteractiveCheck.Checked = ReadBool("KeyboardInteractive");
            this.disablePasswordCheck.Checked = ReadBool("DisablePassword");
            this.utf8Check.Checked = ReadBool("UseUtf8Credentials");
            this.keyboardInteractiveOnceCheck.Checked = ReadBool("KeyboardInteractiveOnce");
        }

        private static bool ReadBool(string name)
        {
            object value = null;
            switch (name)
            {
                case "VerifyHostKey": value = Settings.Store.VerifyHostKey; break;
                case "KeyboardInteractive": value = Settings.Store.KeyboardInteractive; break;
                case "DisablePassword": value = Settings.Store.DisablePassword; break;
                case "UseUtf8Credentials": value = Settings.Store.UseUtf8Credentials; break;
                case "KeyboardInteractiveOnce": value = Settings.Store.KeyboardInteractiveOnce; break;
            }
            if (value is bool)
                return (bool)value;
            bool parsed;
            return value != null && bool.TryParse(value.ToString(), out parsed) && parsed;
        }

        private void UiToSettings()
        {
            Settings.Store.Host = this.hostText.Text.Trim();
            Settings.Store.Port = this.portText.Text.Trim();
            Settings.Store.VerifyHostKey = this.verifyHostKeyCheck.Checked;
            Settings.Store.HostKeyFingerprint = this.fingerprintText.Text.Trim();
            Settings.Store.KnownHostsFile = this.knownHostsText.Text.Trim();
            Settings.Store.KeyboardInteractive = this.keyboardInteractiveCheck.Checked;
            Settings.Store.DisablePassword = this.disablePasswordCheck.Checked;
            Settings.Store.UseUtf8Credentials = this.utf8Check.Checked;
            Settings.Store.KeyboardInteractiveOnce = this.keyboardInteractiveOnceCheck.Checked;
        }

        /// <summary>
        /// Returns why every logon would fail with these settings, or null.
        /// </summary>
        internal static string ValidateSettings(bool verifyHostKey, string fingerprint, string knownHosts, bool keyboardInteractive, bool disablePassword)
        {
            if (verifyHostKey && string.IsNullOrWhiteSpace(fingerprint) && string.IsNullOrWhiteSpace(knownHosts))
                return "Host key verification needs a SHA256 fingerprint or a known hosts file. Enter one of them, or turn off \"Verify SSH host key\".";
            if (disablePassword && !keyboardInteractive)
                return "No authentication method is left. Turn on \"Allow keyboard-interactive password prompts\", or turn off \"Disable SSH password authentication\".";
            return null;
        }

        private void save_Click(object sender, EventArgs e)
        {
            string error = ValidateSettings(this.verifyHostKeyCheck.Checked, this.fingerprintText.Text, this.knownHostsText.Text,
                this.keyboardInteractiveCheck.Checked, this.disablePasswordCheck.Checked);
            if (error != null)
            {
                MessageBox.Show(this, error, "SSHAuth", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            this.UiToSettings();
            this.Close();
        }

        private void cancel_Click(object sender, EventArgs e)
        {
            this.Close();
        }

        private void Btn_help(object sender, EventArgs e)
        {
            System.Diagnostics.Process.Start("https://github.com/felixmarch/pgina-plus/blob/master/doc/plugins/sshauth.md");
        }

        private void fetchFingerprint_Click(object sender, EventArgs e)
        {
            string host = this.hostText.Text.Trim();
            string port = this.portText.Text.Trim();
            if (string.IsNullOrEmpty(host))
            {
                MessageBox.Show(this, "Enter the SSH host first.", "SSHAuth", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (string.IsNullOrEmpty(port))
                port = "22";

            StringBuilder fingerprint = new StringBuilder(128);
            StringBuilder errmsg = new StringBuilder(1024);
            try
            {
                int rc = PluginImpl.ssh_get_hostkey_fingerprint(host, port, fingerprint, fingerprint.Capacity, errmsg, errmsg.Capacity);
                if (rc == 0)
                {
                    this.fingerprintText.Text = fingerprint.ToString();
                    this.verifyHostKeyCheck.Checked = true;
                }
                else
                {
                    MessageBox.Show(this, errmsg.ToString(), "SSHAuth", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            catch (DllNotFoundException)
            {
                MessageBox.Show(this, "The SSHAuth native library is not installed.", "SSHAuth", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void browseKnownHosts_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "Select an OpenSSH known_hosts file";
                dialog.Filter = "known_hosts files|known_hosts;*.txt|All files|*.*";
                dialog.CheckFileExists = true;
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    this.knownHostsText.Text = dialog.FileName;
            }
        }

        private void description_Click(object sender, EventArgs e)
        {

        }

        private void label1_Click(object sender, EventArgs e)
        {

        }

        private void label1_Click_1(object sender, EventArgs e)
        {

        }
    }
}
