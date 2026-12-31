namespace pGina.Plugin.SSHAuth
{
    partial class Configuration
    {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            this.hostLabel = new System.Windows.Forms.Label();
            this.hostText = new System.Windows.Forms.TextBox();
            this.save = new System.Windows.Forms.Button();
            this.hostDescription = new System.Windows.Forms.Label();
            this.cancel = new System.Windows.Forms.Button();
            this.help = new System.Windows.Forms.Button();
            this.portLabel = new System.Windows.Forms.Label();
            this.portText = new System.Windows.Forms.TextBox();
            this.portDescription = new System.Windows.Forms.Label();
            this.verifyHostKeyCheck = new System.Windows.Forms.CheckBox();
            this.fingerprintLabel = new System.Windows.Forms.Label();
            this.fingerprintText = new System.Windows.Forms.TextBox();
            this.fetchFingerprint = new System.Windows.Forms.Button();
            this.knownHostsLabel = new System.Windows.Forms.Label();
            this.knownHostsText = new System.Windows.Forms.TextBox();
            this.browseKnownHosts = new System.Windows.Forms.Button();
            this.keyboardInteractiveCheck = new System.Windows.Forms.CheckBox();
            this.disablePasswordCheck = new System.Windows.Forms.CheckBox();
            this.utf8Check = new System.Windows.Forms.CheckBox();
            this.optionsDescription = new System.Windows.Forms.Label();
            this.SuspendLayout();
            //
            // hostLabel
            //
            this.hostLabel.AutoSize = true;
            this.hostLabel.Location = new System.Drawing.Point(12, 15);
            this.hostLabel.Name = "hostLabel";
            this.hostLabel.Size = new System.Drawing.Size(32, 13);
            this.hostLabel.TabIndex = 0;
            this.hostLabel.Text = "Host:";
            //
            // hostText
            //
            this.hostText.Location = new System.Drawing.Point(110, 12);
            this.hostText.Name = "hostText";
            this.hostText.Size = new System.Drawing.Size(370, 20);
            this.hostText.TabIndex = 1;
            //
            // hostDescription
            //
            this.hostDescription.Location = new System.Drawing.Point(107, 35);
            this.hostDescription.Name = "hostDescription";
            this.hostDescription.Size = new System.Drawing.Size(373, 18);
            this.hostDescription.TabIndex = 2;
            this.hostDescription.Text = "Hostname or address of SSH Server";
            this.hostDescription.Click += new System.EventHandler(this.description_Click);
            //
            // portLabel
            //
            this.portLabel.AutoSize = true;
            this.portLabel.Location = new System.Drawing.Point(12, 62);
            this.portLabel.Name = "portLabel";
            this.portLabel.Size = new System.Drawing.Size(29, 13);
            this.portLabel.TabIndex = 3;
            this.portLabel.Text = "Port:";
            this.portLabel.Click += new System.EventHandler(this.label1_Click);
            //
            // portText
            //
            this.portText.Location = new System.Drawing.Point(110, 59);
            this.portText.Name = "portText";
            this.portText.Size = new System.Drawing.Size(80, 20);
            this.portText.TabIndex = 4;
            //
            // portDescription
            //
            this.portDescription.Location = new System.Drawing.Point(196, 62);
            this.portDescription.Name = "portDescription";
            this.portDescription.Size = new System.Drawing.Size(164, 18);
            this.portDescription.TabIndex = 5;
            this.portDescription.Text = "Usually 22";
            this.portDescription.Click += new System.EventHandler(this.label1_Click_1);
            //
            // verifyHostKeyCheck
            //
            this.verifyHostKeyCheck.AutoSize = true;
            this.verifyHostKeyCheck.Location = new System.Drawing.Point(15, 92);
            this.verifyHostKeyCheck.Name = "verifyHostKeyCheck";
            this.verifyHostKeyCheck.Size = new System.Drawing.Size(196, 17);
            this.verifyHostKeyCheck.TabIndex = 6;
            this.verifyHostKeyCheck.Text = "Verify SSH host key (opt-in)";
            this.verifyHostKeyCheck.UseVisualStyleBackColor = true;
            //
            // fingerprintLabel
            //
            this.fingerprintLabel.AutoSize = true;
            this.fingerprintLabel.Location = new System.Drawing.Point(12, 118);
            this.fingerprintLabel.Name = "fingerprintLabel";
            this.fingerprintLabel.Size = new System.Drawing.Size(62, 13);
            this.fingerprintLabel.TabIndex = 7;
            this.fingerprintLabel.Text = "Fingerprint:";
            //
            // fingerprintText
            //
            this.fingerprintText.Location = new System.Drawing.Point(110, 115);
            this.fingerprintText.Name = "fingerprintText";
            this.fingerprintText.Size = new System.Drawing.Size(370, 20);
            this.fingerprintText.TabIndex = 8;
            //
            // fetchFingerprint
            //
            this.fetchFingerprint.Location = new System.Drawing.Point(486, 113);
            this.fetchFingerprint.Name = "fetchFingerprint";
            this.fetchFingerprint.Size = new System.Drawing.Size(75, 23);
            this.fetchFingerprint.TabIndex = 9;
            this.fetchFingerprint.Text = "Fetch";
            this.fetchFingerprint.UseVisualStyleBackColor = true;
            this.fetchFingerprint.Click += new System.EventHandler(this.fetchFingerprint_Click);
            //
            // knownHostsLabel
            //
            this.knownHostsLabel.AutoSize = true;
            this.knownHostsLabel.Location = new System.Drawing.Point(12, 146);
            this.knownHostsLabel.Name = "knownHostsLabel";
            this.knownHostsLabel.Size = new System.Drawing.Size(92, 13);
            this.knownHostsLabel.TabIndex = 10;
            this.knownHostsLabel.Text = "Known hosts file:";
            //
            // knownHostsText
            //
            this.knownHostsText.Location = new System.Drawing.Point(110, 143);
            this.knownHostsText.Name = "knownHostsText";
            this.knownHostsText.Size = new System.Drawing.Size(370, 20);
            this.knownHostsText.TabIndex = 11;
            //
            // browseKnownHosts
            //
            this.browseKnownHosts.Location = new System.Drawing.Point(486, 141);
            this.browseKnownHosts.Name = "browseKnownHosts";
            this.browseKnownHosts.Size = new System.Drawing.Size(75, 23);
            this.browseKnownHosts.TabIndex = 12;
            this.browseKnownHosts.Text = "Browse";
            this.browseKnownHosts.UseVisualStyleBackColor = true;
            this.browseKnownHosts.Click += new System.EventHandler(this.browseKnownHosts_Click);
            //
            // keyboardInteractiveCheck
            //
            this.keyboardInteractiveCheck.AutoSize = true;
            this.keyboardInteractiveCheck.Location = new System.Drawing.Point(15, 176);
            this.keyboardInteractiveCheck.Name = "keyboardInteractiveCheck";
            this.keyboardInteractiveCheck.Size = new System.Drawing.Size(268, 17);
            this.keyboardInteractiveCheck.TabIndex = 13;
            this.keyboardInteractiveCheck.Text = "Allow keyboard-interactive password prompts";
            this.keyboardInteractiveCheck.UseVisualStyleBackColor = true;
            //
            // disablePasswordCheck
            //
            this.disablePasswordCheck.AutoSize = true;
            this.disablePasswordCheck.Location = new System.Drawing.Point(15, 199);
            this.disablePasswordCheck.Name = "disablePasswordCheck";
            this.disablePasswordCheck.Size = new System.Drawing.Size(196, 17);
            this.disablePasswordCheck.TabIndex = 14;
            this.disablePasswordCheck.Text = "Disable SSH password authentication";
            this.disablePasswordCheck.UseVisualStyleBackColor = true;
            //
            // utf8Check
            //
            this.utf8Check.AutoSize = true;
            this.utf8Check.Location = new System.Drawing.Point(15, 222);
            this.utf8Check.Name = "utf8Check";
            this.utf8Check.Size = new System.Drawing.Size(232, 17);
            this.utf8Check.TabIndex = 15;
            this.utf8Check.Text = "Send user names and passwords as UTF-8";
            this.utf8Check.UseVisualStyleBackColor = true;
            //
            // optionsDescription
            //
            this.optionsDescription.Location = new System.Drawing.Point(12, 246);
            this.optionsDescription.Name = "optionsDescription";
            this.optionsDescription.Size = new System.Drawing.Size(549, 58);
            this.optionsDescription.TabIndex = 16;
            this.optionsDescription.Text = "All new options are off by default. Host key verification needs a SHA256 fingerprint or a known_hosts file. Keyboard-interactive answers every prompt with the typed password, also later prompts such as one for a one-time code. Choose \"Send the password only once\" to answer only the first prompt.";
            //
            // help
            //
            this.help.Location = new System.Drawing.Point(15, 314);
            this.help.Name = "help";
            this.help.Size = new System.Drawing.Size(75, 23);
            this.help.TabIndex = 17;
            this.help.Text = "Help";
            this.help.UseVisualStyleBackColor = true;
            this.help.Click += new System.EventHandler(this.Btn_help);
            //
            // cancel
            //
            this.cancel.Location = new System.Drawing.Point(405, 314);
            this.cancel.Name = "cancel";
            this.cancel.Size = new System.Drawing.Size(75, 23);
            this.cancel.TabIndex = 18;
            this.cancel.Text = "Cancel";
            this.cancel.UseVisualStyleBackColor = true;
            this.cancel.Click += new System.EventHandler(this.cancel_Click);
            //
            // save
            //
            this.save.Location = new System.Drawing.Point(486, 314);
            this.save.Name = "save";
            this.save.Size = new System.Drawing.Size(75, 23);
            this.save.TabIndex = 19;
            this.save.Text = "Save";
            this.save.UseVisualStyleBackColor = true;
            this.save.Click += new System.EventHandler(this.save_Click);
            //
            // Configuration
            //
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 13F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(576, 352);
            this.Controls.Add(this.optionsDescription);
            this.Controls.Add(this.utf8Check);
            this.Controls.Add(this.disablePasswordCheck);
            this.Controls.Add(this.keyboardInteractiveCheck);
            this.Controls.Add(this.browseKnownHosts);
            this.Controls.Add(this.knownHostsText);
            this.Controls.Add(this.knownHostsLabel);
            this.Controls.Add(this.fetchFingerprint);
            this.Controls.Add(this.fingerprintText);
            this.Controls.Add(this.fingerprintLabel);
            this.Controls.Add(this.verifyHostKeyCheck);
            this.Controls.Add(this.portDescription);
            this.Controls.Add(this.portText);
            this.Controls.Add(this.portLabel);
            this.Controls.Add(this.help);
            this.Controls.Add(this.cancel);
            this.Controls.Add(this.hostDescription);
            this.Controls.Add(this.save);
            this.Controls.Add(this.hostText);
            this.Controls.Add(this.hostLabel);
            this.FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.Name = "Configuration";
            this.StartPosition = System.Windows.Forms.FormStartPosition.CenterParent;
            this.Text = "SSHAuth Configuration";
            this.ResumeLayout(false);
            this.PerformLayout();

        }

        #endregion

        private System.Windows.Forms.Label hostLabel;
        private System.Windows.Forms.TextBox hostText;
        private System.Windows.Forms.Button save;
        private System.Windows.Forms.Label hostDescription;
        private System.Windows.Forms.Button cancel;
        private System.Windows.Forms.Button help;
        private System.Windows.Forms.Label portLabel;
        private System.Windows.Forms.TextBox portText;
        private System.Windows.Forms.Label portDescription;
        private System.Windows.Forms.CheckBox verifyHostKeyCheck;
        private System.Windows.Forms.Label fingerprintLabel;
        private System.Windows.Forms.TextBox fingerprintText;
        private System.Windows.Forms.Button fetchFingerprint;
        private System.Windows.Forms.Label knownHostsLabel;
        private System.Windows.Forms.TextBox knownHostsText;
        private System.Windows.Forms.Button browseKnownHosts;
        private System.Windows.Forms.CheckBox keyboardInteractiveCheck;
        private System.Windows.Forms.CheckBox disablePasswordCheck;
        private System.Windows.Forms.CheckBox utf8Check;
        private System.Windows.Forms.Label optionsDescription;
    }
}
