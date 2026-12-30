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
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace pGina.Plugin.SessionLimit
{
    public partial class Configuration : Form
    {
        public Configuration()
        {
            InitializeComponent();

            InitUI();

            m_options = new pGina.Plugin.Common.OptionsEditor(PluginImpl.PluginUuid, "Session Limit - Warning before logoff")
                .Bool(LogoffWarning.EnabledSetting, "Warn users before their session is logged off")
                .Text(LogoffWarning.MinutesSetting, "Minutes before the logoff (comma separated):", LogoffWarning.DefaultMinutes,
                    "Sessions are checked once a minute, so a warning can appear up to 30 seconds early or late.", LogoffWarning.EnabledSetting,
                    v => { int[] m = LogoffWarning.ParseMinutes(v[0]); return m == null || m.Length == 0 ? "Enter one or more numbers of minutes between 1 and 1440, e.g. 5,1." : null; })
                .Text(LogoffWarning.TitleSetting, "Title:", LogoffWarning.DefaultTitle, null, LogoffWarning.EnabledSetting)
                .Text(LogoffWarning.MessageSetting, "Message:", LogoffWarning.DefaultMessage,
                    "%m = minutes left, %l = time limit in minutes, \\n = new line.", LogoffWarning.EnabledSetting);
            m_options.AttachTo(this, "Warning before logoff...");
        }

        private pGina.Plugin.Common.OptionsEditor m_options = null;

        private void InitUI()
        {
            int globalLimit = Settings.Store.GlobalLimit;
            globalLimitTB.Text = globalLimit + "";
        }

        private bool Save()
        {
            int limit = 0;
            try
            {
                limit = Convert.ToInt32(globalLimitTB.Text);
            }
            catch( FormatException )
            {
                MessageBox.Show("Time limit must be a positive integer.");
                return false;
            }

            if( limit < 0 )
            {
                MessageBox.Show("Time limit must be a positive integer.");
                return false;
            }

            Settings.Store.GlobalLimit = limit;
            m_options.Save();
            return true;
        }

        private void cancelButton_Click(object sender, EventArgs e)
        {
            this.DialogResult = DialogResult.Cancel;
            this.Close();
        }

        private void saveButton_Click(object sender, EventArgs e)
        {
            if (Save())
            {
                this.DialogResult = DialogResult.OK;
                this.Close();
            }
        }
    }
}
