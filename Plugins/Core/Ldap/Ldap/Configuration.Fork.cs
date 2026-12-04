/*
	Copyright (c) 2013, pGina Team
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

namespace pGina.Plugin.Ldap
{
    /// <summary>
    /// "Advanced" tab of the LDAP configuration with the settings of the features
    /// ported from the pGina fork: certificate host name verification and the
    /// attribute converter.  Built in code to leave the designer file untouched.
    /// </summary>
    public partial class Configuration
    {
        private CheckBox m_verifyCertHostnameCb = null;
        private DataGridView m_attribConvDgv = null;

        private void InitForkUI()
        {
            TabPage page = new TabPage("Advanced");
            page.Padding = new Padding(6);

            m_verifyCertHostnameCb = new CheckBox();
            m_verifyCertHostnameCb.Text = "Verify that the server certificate was issued for the LDAP host name (recommended)";
            m_verifyCertHostnameCb.AutoSize = true;
            m_verifyCertHostnameCb.Location = new Point(9, 9);
            descriptionToolTip.SetToolTip(m_verifyCertHostnameCb,
                "Used with SSL/StartTLS and \"Validate Server Certificate\" when no certificate file is set.\n" +
                "The LDAP host must be configured with a name (or IP address) contained in the certificate.");
            page.Controls.Add(m_verifyCertHostnameCb);

            Label label = new Label();
            label.AutoSize = true;
            label.MaximumSize = new Size(640, 0);
            label.Location = new Point(6, 38);
            label.Text = "Attribute converter: after a successful LDAP authentication, copy LDAP attributes of the user " +
                "into the user information used by other plugins (e.g. Email, LoginScript, usri4_profile for roaming " +
                "profiles, pgSMB_* for pgSMB2, script_* for the scripting plugin).";
            page.Controls.Add(label);

            m_attribConvDgv = new DataGridView();
            m_attribConvDgv.Location = new Point(9, 80);
            m_attribConvDgv.Size = new Size(640, 300);
            m_attribConvDgv.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            m_attribConvDgv.AllowUserToAddRows = true;
            m_attribConvDgv.AllowUserToDeleteRows = true;
            m_attribConvDgv.RowHeadersVisible = true;
            m_attribConvDgv.SelectionMode = DataGridViewSelectionMode.FullRowSelect;

            DataGridViewComboBoxColumn propCol = new DataGridViewComboBoxColumn();
            propCol.Name = "Property";
            propCol.HeaderText = "User information property";
            propCol.Width = 250;
            propCol.Items.AddRange(LdapServer.ConvertibleProperties);
            m_attribConvDgv.Columns.Add(propCol);

            DataGridViewTextBoxColumn attrCol = new DataGridViewTextBoxColumn();
            attrCol.Name = "Attribute";
            attrCol.HeaderText = "LDAP attribute";
            attrCol.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            m_attribConvDgv.Columns.Add(attrCol);

            page.Controls.Add(m_attribConvDgv);
            tabControl1.TabPages.Add(page);
        }

        private void LoadForkSettings()
        {
            if (m_attribConvDgv == null)
                return;

            bool verifyHostname = Settings.Store.VerifyCertHostname;
            m_verifyCertHostnameCb.Checked = verifyHostname;

            m_attribConvDgv.Rows.Clear();
            string[] attribConv = Settings.Store.AttribConv;
            foreach (string entry in attribConv)
            {
                string[] parts = entry.Split(new char[] { '\t' }, 2);
                if (parts.Length != 2)
                    continue;
                string property = LdapServer.ConvertibleProperties.FirstOrDefault(p => p.Equals(parts[0].Trim(), StringComparison.CurrentCultureIgnoreCase));
                if (property == null)
                    continue;
                m_attribConvDgv.Rows.Add(property, parts[1].Trim());
            }
        }

        private void StoreForkSettings()
        {
            if (m_attribConvDgv == null)
                return;

            Settings.Store.VerifyCertHostname = m_verifyCertHostnameCb.Checked;

            List<string> entries = new List<string>();
            foreach (DataGridViewRow row in m_attribConvDgv.Rows)
            {
                if (row.IsNewRow)
                    continue;
                string property = row.Cells[0].Value as string;
                string attribute = row.Cells[1].Value as string;
                if (string.IsNullOrEmpty(property) || string.IsNullOrEmpty(attribute) || attribute.Trim().Length == 0)
                    continue;
                entries.Add(string.Format("{0}\t{1}", property, attribute.Trim()));
            }
            Settings.Store.AttribConv = entries.ToArray();
        }
    }
}
