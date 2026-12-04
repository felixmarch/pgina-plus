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
using System.Linq;
using System.Text;
using System.Security.Principal;

namespace pGina.Shared.Types
{
    public class UserInformation
    {
        /// <summary>
        /// The list of groups for the user account
        /// </summary>
        public List<GroupInformation> Groups { get; set; }

        // Currently ignored if plugin sets this.. but possibly useful if we go LSA in the future...
        /// <summary>
        /// The SID for the user (currently ignored)
        /// </summary>
        public SecurityIdentifier SID { get; set; }
        
        /// <summary>
        /// The username provided by the user.
        /// </summary>
        public string OriginalUsername { get; set; } 

        /// <summary>
        /// The password provided by the user.
        /// </summary>
        public string OriginalPassword { get; set; }
 
        /// <summary>
        /// The username
        /// </summary>
        public string Username { get; set; }

        /// <summary>
        /// The domain (a null value indicates that this is a local account).
        /// </summary>
        public string Domain { get; set; } 

        /// <summary>
        /// The password
        /// </summary>
        public string Password { get; set; }

        /// <summary>
        /// Description of this user
        /// </summary>
        public string Description { get; set; }

        /// <summary>
        /// The full name associated with this user account.
        /// </summary>
        public string Fullname { get; set; }

        // ------------------------------------------------------------------
        // Additional properties ported from the pGina fork (MutonUfoAI/pgina).
        //
        // The original properties above keep their original semantics (they may
        // be null, a null Domain means "local account", a null SID means "unknown").
        // The new properties below never return null (an unset string returns "")
        // so that plugins ported from the fork can rely on that.
        // ------------------------------------------------------------------

        /// <summary>
        /// true if SID is set (and is not the "Nobody" SID S-1-0-0)
        /// </summary>
        public bool HasSID
        {
            get
            {
                return SID != null && !SID.Value.Equals("S-1-0-0", StringComparison.CurrentCultureIgnoreCase);
            }
        }

        /// <summary>
        /// The Windows session ID of the logon (if known)
        /// </summary>
        public int SessionID { get; set; }

        /// <summary>
        /// The old password (password change at logon)
        /// </summary>
        public string oldPassword { get { return NotNull(_oldPassword); } set { _oldPassword = value; } }
        private string _oldPassword;

        /// <summary>
        /// Is password expired
        /// </summary>
        public bool PasswordEXP { get; set; }

        /// <summary>
        /// how long until the password does expire
        /// </summary>
        public TimeSpan PasswordEXPcntr { get; set; }

        /// <summary>
        /// The email address associated with this user account.
        /// </summary>
        public string Email { get { return NotNull(_Email); } set { _Email = value; } }
        private string _Email;

        /// <summary>
        /// The LoginScript associated with this user account.
        /// </summary>
        public string LoginScript { get { return NotNull(_LoginScript); } set { _LoginScript = value; } }
        private string _LoginScript;

        /// <summary>
        /// The Local Profile Path associated with this user account.
        /// </summary>
        public string LocalProfilePath { get { return NotNull(_LocalProfilePath); } set { _LocalProfilePath = value; } }
        private string _LocalProfilePath;

        /// <summary>
        /// User Profile: Full Name
        /// </summary>
        public string usri4_full_name { get { return NotNull(_usri4_full_name); } set { _usri4_full_name = value; } }
        private string _usri4_full_name;

        /// <summary>
        /// User Profile: max profile size in kbytes
        /// </summary>
        public UInt32 usri4_max_storage { get; set; }

        /// <summary>
        /// User Profile: Where to store the roaming profile
        /// </summary>
        public string usri4_profile { get { return NotNull(_usri4_profile); } set { _usri4_profile = value; } }
        private string _usri4_profile;

        /// <summary>
        /// User Profile: Home drive letter
        /// </summary>
        public string usri4_home_dir_drive { get { return NotNull(_usri4_home_dir_drive); } set { _usri4_home_dir_drive = value; } }
        private string _usri4_home_dir_drive;

        /// <summary>
        /// User Profile: Home drive path
        /// </summary>
        public string usri4_home_dir { get { return NotNull(_usri4_home_dir); } set { _usri4_home_dir = value; } }
        private string _usri4_home_dir;

        /// <summary>
        /// User Profile: pgSMB plugin: compressed filename %u.wim
        /// </summary>
        public string pgSMB_Filename { get { return NotNull(_pgSMB_Filename); } set { _pgSMB_Filename = value; } }
        private string _pgSMB_Filename;

        /// <summary>
        /// User Profile: pgSMB plugin: profile share name
        /// </summary>
        public string pgSMB_SMBshare { get { return NotNull(_pgSMB_SMBshare); } set { _pgSMB_SMBshare = value; } }
        private string _pgSMB_SMBshare;

        /// <summary>
        /// scripting plugin: script(s) to run in the authentication stage (as SYSTEM)
        /// </summary>
        public string script_authe_sys { get { return NotNull(_script_authe_sys); } set { _script_authe_sys = value; } }
        private string _script_authe_sys;

        /// <summary>
        /// scripting plugin: script(s) to run in the authorization stage (as SYSTEM)
        /// </summary>
        public string script_autho_sys { get { return NotNull(_script_autho_sys); } set { _script_autho_sys = value; } }
        private string _script_autho_sys;

        /// <summary>
        /// scripting plugin: script(s) to run in the gateway stage (as SYSTEM)
        /// </summary>
        public string script_gateway_sys { get { return NotNull(_script_gateway_sys); } set { _script_gateway_sys = value; } }
        private string _script_gateway_sys;

        /// <summary>
        /// scripting plugin: script(s) to run in the notification stage (as SYSTEM)
        /// </summary>
        public string script_notification_sys { get { return NotNull(_script_notification_sys); } set { _script_notification_sys = value; } }
        private string _script_notification_sys;

        /// <summary>
        /// scripting plugin: script(s) to run in the notification stage (as the user)
        /// </summary>
        public string script_notification_usr { get { return NotNull(_script_notification_usr); } set { _script_notification_usr = value; } }
        private string _script_notification_usr;

        /// <summary>
        /// scripting plugin: script(s) to run in the change password stage (as SYSTEM)
        /// </summary>
        public string script_changepwd_sys { get { return NotNull(_script_changepwd_sys); } set { _script_changepwd_sys = value; } }
        private string _script_changepwd_sys;

        /// <summary>
        /// scripting plugin: script(s) to run in the change password stage (as the user)
        /// </summary>
        public string script_changepwd_usr { get { return NotNull(_script_changepwd_usr); } set { _script_changepwd_usr = value; } }
        private string _script_changepwd_usr;

        private static string NotNull(string s)
        {
            return (s == null) ? "" : s;
        }

        public UserInformation()
        {
            Groups = new List<GroupInformation>();
        }

        public bool InGroup(GroupInformation group)
        {
            foreach (GroupInformation exGroup in Groups)
            {
                if (exGroup.Name == group.Name)
                {
                    // Copy new sid if old isn't set
                    if (exGroup.SID == null && group.SID != null)
                        exGroup.SID = group.SID;

                    return true;
                }

                if (exGroup.SID != null && group.SID != null && exGroup.SID == group.SID)
                    return true;
            }

            return false;
        }

        // Adds a group and checks for duplicates (skips if dupl)        
        public bool AddGroup(GroupInformation group)
        {
            if (!InGroup(group))
            {
                // No dupl
                Groups.Add(group);
                return true;
            }

            return false;
        }
    }
}
