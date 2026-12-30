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
using System.Linq;
using System.Text;

using System.DirectoryServices.Protocols;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Net;
using System.IdentityModel.Selectors;
using System.IdentityModel.Tokens;
using System.IO;
using System.Text.RegularExpressions;
using pGina.Shared.Types;
using System.Xml.Serialization;

namespace pGina.Plugin.Ldap
{
    public class LdapServer : IDisposable
    {
        private log4net.ILog m_logger = log4net.LogManager.GetLogger("LdapServer");
        
        /// <summary>
        /// The connection object.
        /// </summary>
        private LdapConnection m_conn = null;

        /// <summary>
        /// The server identification (host,port)
        /// </summary>
        private LdapDirectoryIdentifier m_serverIdentifier;

        /// <summary>
        /// Encryption method
        /// </summary>
        private Settings.EncryptionMethod m_encryptionMethod;

        /// <summary>
        /// Whether or not to verify the SSL certificate
        /// </summary>
        private bool m_verifyCert;

        /// <summary>
        /// The SSL certificate to verify against (if required)
        /// </summary>
        private X509Certificate2 m_cert;

        /// <summary>
        /// The number of seconds to wait for a connection before giving up.
        /// </summary>
        public int Timeout { get; set; }

        // ---- optional features (pGina Plus 1.1.0) ----
        private bool m_nestedGroups, m_escape, m_adMessages;
        private bool m_certRejected = false;
        [ThreadStatic] private static bool t_certRejected;

        /// <summary>true if the server certificate was rejected on this thread since the last constructor call.</summary>
        internal static bool LastCertificateRejected { get { return t_certRejected; } }

        /// <summary>
        /// true if the error means that the server can't be reached.  Windows reports a
        /// rejected certificate as "server unavailable" too; that doesn't count.
        /// </summary>
        internal bool IsUnavailable(Exception e)
        {
            LdapException le = e as LdapException;
            return le != null && !m_certRejected && LdapExtensions.IsUnavailableCode(le.ErrorCode);
        }

        public LdapServer()
        {
            t_certRejected = false;
            pGina.Plugin.Common.OptionalSettings options = new pGina.Plugin.Common.OptionalSettings(LdapPlugin.LdapUuid);
            m_nestedGroups = options.GetBool(LdapExtensions.NestedGroupsSetting, false);
            m_escape = options.GetBool(LdapExtensions.EscapeSetting, false);
            m_adMessages = options.GetBool(LdapExtensions.AdMessagesSetting, false);

            m_conn = null;
            m_cert = null;
            Timeout = Settings.Store.LdapTimeout;
            int encMethod = Settings.Store.EncryptionMethod;
            m_encryptionMethod = (Settings.EncryptionMethod)Enum.ToObject(typeof(Settings.EncryptionMethod), encMethod);
            m_verifyCert = Settings.Store.RequireCert;
            string certFile = Settings.Store.ServerCertFile;
            if ((m_encryptionMethod == Settings.EncryptionMethod.START_TLS || m_encryptionMethod == Settings.EncryptionMethod.TLS_SSL) && m_verifyCert)
            {
                m_logger.DebugFormat("Loading server certificate: {0}", certFile);
                if ( !string.IsNullOrEmpty(certFile) && File.Exists(certFile))
                {
                    m_cert = new X509Certificate2(certFile);
                }
                else
                    m_logger.DebugFormat("Certificate file not provided or not found, will validate against Windows store.", certFile);
            }

            string[] hosts = Settings.Store.LdapHost;
            int port = Settings.Store.LdapPort;
            m_serverIdentifier = new LdapDirectoryIdentifier(hosts, port, false, false);

            m_logger.DebugFormat("Initializing LdapServer host(s): [{0}], port: {1}, encryption = {2}, verifyCert = {3}",
                string.Join(", ", hosts), port, m_encryptionMethod.ToString(), m_verifyCert);

            this.Connect();
        }

        private void Connect()
        {
            // Are we re-connecting?  If so, close the previous connection.
            if (m_conn != null)
            {
                this.Close();
            }

            m_conn = new LdapConnection(m_serverIdentifier)
            {
                Timeout = new System.TimeSpan(0, 0, this.Timeout)
            };
            m_logger.DebugFormat("Timeout set to {0} seconds.", Timeout);

            // Session options
            m_conn.SessionOptions.ProtocolVersion = 3;
            m_conn.SessionOptions.SecureSocketLayer = (m_encryptionMethod == Settings.EncryptionMethod.TLS_SSL);
            
            if( m_encryptionMethod == Settings.EncryptionMethod.TLS_SSL || m_encryptionMethod == Settings.EncryptionMethod.START_TLS )
                m_conn.SessionOptions.VerifyServerCertificate += this.VerifyCert;

            // If we're configured to do so, start the TLS
            if( m_encryptionMethod == Settings.EncryptionMethod.START_TLS )
            {
                m_logger.DebugFormat("Starting TLS...");
                m_conn.SessionOptions.StartTransportLayerSecurity(null);
            }
        }

        /// <summary>
        /// This is the verify certificate callback method used when initially binding to the
        /// LDAP server.  This manages all certificate validation.
        /// </summary>
        /// <param name="conn">The LDAP connection.</param>
        /// <param name="cert">The server's certificate</param>
        /// <returns>true if verification succeeds, false otherwise.</returns>
        private bool VerifyCert(LdapConnection conn, X509Certificate cert)
        {
            bool ok = false;
            try
            {
                ok = VerifyCertInternal(conn, cert);
                return ok;
            }
            finally
            {
                if (!ok)
                {
                    m_certRejected = true;
                    t_certRejected = true;
                }
            }
        }

        private bool VerifyCertInternal(LdapConnection conn, X509Certificate cert)
        {
            m_logger.Debug("VerifyCert(...)");
            m_logger.DebugFormat("Verifying certificate from host: {0}", conn.SessionOptions.HostName);

            // Convert to X509Certificate2
            X509Certificate2 serverCert = new X509Certificate2(cert);

            // If we don't need to verify the cert, the verification succeeds
            if (!m_verifyCert)
            {
                m_logger.Debug("Server certificate accepted without verification.");
                return true;
            }

            // If the certificate is null, then we verify against the machine's/user's certificate store
            if (m_cert == null)
            {
                m_logger.Debug("Verifying server cert with Windows store.");
                
                // We set the RevocationMode to NoCheck because most custom (self-generated) CAs
                // do not work properly with revocation lists.  This is slightly less secure, but
                // the most common use case for this plugin probably doesn't rely on revocation
                // lists.
                X509ChainPolicy policy = new X509ChainPolicy() { 
                    RevocationMode = X509RevocationMode.NoCheck 
                };
                
                // Create a validator using the policy
                X509CertificateValidator validator = X509CertificateValidator.CreatePeerOrChainTrustValidator(false,policy);
                try
                {
                    validator.Validate(serverCert);

                    // Check that the certificate was issued for this server, otherwise any
                    // certificate signed by a trusted CA would be accepted (man in the middle).
                    bool verifyHostname = Settings.Store.VerifyCertHostname;
                    if (verifyHostname)
                    {
                        string host = conn.SessionOptions.HostName;
                        if (!CertificateMatchesHost(serverCert, host))
                        {
                            m_logger.ErrorFormat("Server certificate validation failed: the certificate ({0}) was not issued for the host {1}. " +
                                "Configure the LDAP host with a name contained in the certificate, or disable the host name check (VerifyCertHostname).",
                                serverCert.Subject, host);
                            return false;
                        }
                    }
                    else
                    {
                        m_logger.Warn("The host name of the server certificate is not verified (VerifyCertHostname is disabled).");
                    }

                    // If we get here, validation succeeded.
                    m_logger.Debug("Server certificate verification succeeded.");
                    return true;
                }
                catch (SecurityTokenValidationException e)
                {
                    m_logger.ErrorFormat("Server certificate validation failed: {0}", e.Message);
                    return false;
                }
            }
            else
            {
                m_logger.Debug("Validating server certificate with provided certificate.");

                // Verify against the provided cert by comparing the thumbprint
                bool result = m_cert.Thumbprint == serverCert.Thumbprint;
                if (result) m_logger.Debug("Server certificate validated.");
                else m_logger.Debug("Server certificate validation failed.");
                return result;
            }
        }

        /// <summary>
        /// Returns true if the certificate's subject CN or one of its subject alternative
        /// names (DNS name or IP address) matches the host name.  Wildcards ("*.example.com")
        /// match exactly one label.  (Based on the fix by Emmanuel Dreyfus in the pGina fork.)
        /// </summary>
        public static bool CertificateMatchesHost(X509Certificate2 cert, string host)
        {
            if (cert == null || string.IsNullOrEmpty(host))
                return false;

            host = host.Trim().TrimEnd('.');
            List<string> names = new List<string>();

            // subject alternative names
            foreach (X509Extension extension in cert.Extensions)
            {
                if (extension.Oid.Value == "2.5.29.17")
                {
                    AsnEncodedData asndata = new AsnEncodedData(extension.Oid, extension.RawData);
                    // one entry per line, e.g. "DNS Name=ldap.example.com" (the label is localized)
                    foreach (string line in asndata.Format(true).Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        int i = line.IndexOf('=');
                        if (i > 0)
                            names.Add(line.Substring(i + 1).Trim());
                    }
                }
            }

            // subject common name
            string cn = cert.GetNameInfo(X509NameType.SimpleName, false);
            if (!string.IsNullOrEmpty(cn))
                names.Add(cn.Trim());

            foreach (string name in names)
            {
                string n = name.TrimEnd('.');
                if (string.Equals(n, host, StringComparison.OrdinalIgnoreCase))
                    return true;

                // wildcard, matches exactly one label
                if (n.StartsWith("*.") && host.Contains('.'))
                {
                    string hostSuffix = host.Substring(host.IndexOf('.'));
                    if (string.Equals(n.Substring(1), hostSuffix, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Tries to bind to the server anonymously.  Throws LdapException if the
        /// bind fails.
        /// </summary>
        public void Bind()
        {
            if (m_conn == null)
                throw new LdapException("Bind attempted when server is not connected.");

            m_logger.DebugFormat("Attempting anonymous bind", m_conn.SessionOptions.HostName);

            m_conn.AuthType = AuthType.Anonymous;
            m_conn.Credential = null;
            try
            {
                m_conn.Bind();
                m_logger.DebugFormat("Successful bind to {0}", m_conn.SessionOptions.HostName);
            }
            catch (LdapException e)
            {
                m_logger.ErrorFormat("LdapException: {0} {1}", e.Message, e.ServerErrorMessage);
                throw e;
            }
            catch (InvalidOperationException e)
            {
                // This shouldn't happen, but log it and re-throw
                m_logger.ErrorFormat("InvalidOperationException: {0}", e.Message);
                throw e;
            }
        }

        public void BindForSearch()
        {
            string searchDn = Settings.Store.SearchDN;
            string searchPw = Settings.Store.GetEncryptedSetting("SearchPW");

            if (string.IsNullOrEmpty(searchDn))
                // Bind anonymously
                this.Bind();
            else
                // Bind with credentials
                this.Bind(new NetworkCredential(searchDn, searchPw));
        }

        /// <summary>
        /// Try to bind to the LDAP server with the given credentials.  This uses
        /// basic authentication.  Throws LdapException if the bind fails.
        /// </summary>
        /// <param name="creds">The credentials to use when binding.</param>
        public void Bind(NetworkCredential creds)
        {
            if (m_conn == null)
                throw new LdapException("Bind attempted when server is not connected.");

            m_logger.DebugFormat("Attempting bind as {0}", creds.UserName);

            m_conn.AuthType = AuthType.Basic;

            try
            {
                m_conn.Bind(creds);
                m_logger.DebugFormat("Successful bind to {0} as {1}", m_conn.SessionOptions.HostName, creds.UserName);
            }
            catch (LdapException e)
            {
                m_logger.ErrorFormat("LdapException: {0} {1}", e.Message, e.ServerErrorMessage);
                throw e;
            }
            catch (InvalidOperationException e)
            {
                // This shouldn't happen, but log it and re-throw
                m_logger.ErrorFormat("InvalidOperationException: {0}", e.Message);
                throw e;
            }
        }

        public void Close()
        {
            if (m_conn != null)
            {
                m_logger.DebugFormat("Closing LDAP connection to {0}.", m_conn.SessionOptions.HostName);
                if( m_encryptionMethod == Settings.EncryptionMethod.START_TLS )
                {
                    m_logger.DebugFormat("Stopping TLS");
                    try
                    {
                        m_conn.SessionOptions.StopTransportLayerSecurity();

                    } catch(Exception e)
                    {
                        m_logger.DebugFormat("Stopping TLS Failed, but continuing with disconnect...");
                    }
                }
                m_conn.Dispose();
                m_conn = null;
                m_logger.DebugFormat("Disposed of connection.");
            }
        }

        /// <summary>
        /// Does a search in the subtree at searchBase, using the filter provided and 
        /// returns the DN of the first match.
        /// </summary>
        /// <param name="searchBase">The DN of the root of the subtree for the search (search context).</param>
        /// <param name="filter">The search filter.</param>
        /// <returns>The DN of the first match, or null if no matches are found.</returns>
        public string FindFirstDN(string searchBase, string filter)
        {
            SearchRequest req = new SearchRequest(searchBase, filter, System.DirectoryServices.Protocols.SearchScope.Subtree, null);
            req.Aliases = (DereferenceAlias)((int)Settings.Store.Dereference);
            SearchResponse resp = (SearchResponse)m_conn.SendRequest(req);

            if (resp.Entries.Count > 0)
            {
                return resp.Entries[0].DistinguishedName;
            }

            return null;
        }

        public bool MemberOfGroup(string user, string group)
        {
            string groupDn = Settings.Store.GroupDnPattern;
            string groupAttribute = Settings.Store.GroupMemberAttrib;
            string groupGidAttribute = Settings.Store.GroupGidAttrib;
            string groupGidAttributeIU = Settings.Store.GroupGidAttribIU;

            if (string.IsNullOrEmpty(groupDn))
                throw new Exception("Can't resolve group DN, group DN pattern missing.");

            if (string.IsNullOrEmpty(groupAttribute))
                throw new Exception("Can't resolve group membership, group attribute missing.");

            groupDn = Regex.Replace(groupDn, @"\%g", group);

            string target = user;

            // If the group attribute is "uniqueMember" or "member" then the LDAP server
            // is using groupOfUniqueNames or groupOfNames object class.  The group
            // list uses full DNs instead of just uids, so we need to expand the
            // username to the full DN.
            if (groupAttribute.Equals("uniqueMember", StringComparison.CurrentCultureIgnoreCase) ||
                groupAttribute.Equals("member", StringComparison.CurrentCultureIgnoreCase))
            {
                // Try to generate the full DN for the user.
                m_logger.DebugFormat("Attempting to generate DN for user {0}", user);
                target = this.GetUserDN(user);
                if (target == null)
                {
                    m_logger.Error("Unable to generate DN for user, using username.");
                    target = user;
                }
            }

            string filter = string.Format("({0}={1})", groupAttribute, m_escape ? LdapExtensions.EscapeFilterValue(target) : target);

            m_logger.DebugFormat("Searching for group membership, DN: {0}  Filter: {1}", groupDn, filter);
            try
            {
                
                // Basic group check
                SearchRequest req = new SearchRequest(groupDn, filter, SearchScope.Base, new string[] {"dn"});
                req.Aliases = (DereferenceAlias)((int)Settings.Store.Dereference);
                SearchResponse resp = (SearchResponse)m_conn.SendRequest(req);

                if( resp.Entries.Count > 0)
                {
                    return true;
                }

                if (m_nestedGroups && IsNestedMember(user, groupDn))
                    return true;

                
                //We go and search for the GID of a group and see if the user has this GID set to.
                //A group should only have 1 GID set, a user can have more than 1.
                //We only check this if the user provides us with Attributes.
                //We need not use this method if the user was allready found using the default way above.
                //If this fails, we return 'False'
                

                // Check if we have attributes to search for
                if (!string.IsNullOrEmpty(groupGidAttribute) && 
                    !string.IsNullOrEmpty(groupGidAttributeIU ) )
                {
                    m_logger.DebugFormat("User not found in group, trying GID method");
                    m_logger.DebugFormat("Using groupGidAttribute '{0}' to search for the GID", groupGidAttribute, target, groupDn);

                // Go get the GID for the group
                SearchRequest gidReq = new SearchRequest(groupDn, groupGidAttribute+"=*", SearchScope.Base, new string[] { groupGidAttribute });
                gidReq.Aliases = (DereferenceAlias)((int)Settings.Store.Dereference);
                SearchResponse gidResp = (SearchResponse)m_conn.SendRequest(gidReq);

                    // Check if we have one, and only one response
                    if (gidResp.Entries.Count == 1 && gidResp.Entries[0].Attributes[groupGidAttribute].Count == 1)
                    {

                        // Put the first answer in a string
                        string gidForGroup = gidResp.Entries[0].Attributes[groupGidAttribute][0].ToString();

                        m_logger.DebugFormat("Found GID to be {0}",  gidForGroup);

                        string gidFilter = string.Format("({0}={1})", groupGidAttributeIU, gidForGroup);
                        string userDN = FindUserDN(user);

                        m_logger.DebugFormat("Searching in '{0}' for {1} ", userDN, gidFilter);


                        //Go search to check is user is member
                        SearchRequest gidIUReq = new SearchRequest(userDN, gidFilter, SearchScope.Base, new string[] { groupGidAttributeIU });
                        gidIUReq.Aliases = (DereferenceAlias)((int)Settings.Store.Dereference);
                        SearchResponse gidIUResp = (SearchResponse)m_conn.SendRequest(gidIUReq);

                        return  gidIUResp.Entries.Count > 0;
                
                    }
                    else
                    {
                        m_logger.DebugFormat("Could not find the GID ({0}) for group {1}",groupGidAttribute, groupDn);

                    }

                }
                

                //Nothing was found
                return false;

            }
            catch (DirectoryOperationException e)
            {
                m_logger.ErrorFormat("Error when checking for group membership: {0}", e.Message);
                return false;
            }
        }

        /// <summary>
        /// Checks direct and nested membership in an Active Directory group.
        /// </summary>
        private bool IsNestedMember(string user, string groupDn)
        {
            string userDn = this.GetUserDN(user);
            if (string.IsNullOrEmpty(userDn))
                return false;

            if (!LdapExtensions.IsDnPattern(userDn))
            {
                // bound with a plain name such as user@example.com: look up the DN
                string domain = LdapExtensions.DomainOf(groupDn);
                if (domain == null)
                {
                    m_logger.ErrorFormat("Nested groups: can't find the domain in the group DN {0}.", groupDn);
                    return false;
                }
                string lookup = LdapExtensions.BindNameFilter(userDn);
                SearchRequest find = new SearchRequest(domain, lookup, SearchScope.Subtree, new string[] { "1.1" });
                SearchResponse found = (SearchResponse)m_conn.SendRequest(find);
                if (found.Entries.Count == 0)
                {
                    m_logger.WarnFormat("Nested groups: no object found in {0} for {1}.", domain, lookup);
                    return false;
                }
                userDn = found.Entries[0].DistinguishedName;
            }

            string filter = LdapExtensions.NestedMemberFilter(userDn);
            m_logger.DebugFormat("Searching for nested group membership, DN: {0}  Filter: {1}", groupDn, filter);
            SearchRequest req = new SearchRequest(groupDn, filter, SearchScope.Base, new string[] { "1.1" });
            SearchResponse resp = (SearchResponse)m_conn.SendRequest(req);
            return resp.Entries.Count > 0;
        }

        /// <summary>
        /// Changes the password of the user authenticated last with the Password Modify
        /// extended operation (RFC 3062).  The server hashes the password.
        /// </summary>
        internal void ModifyPassword(string oldPassword, string newPassword)
        {
            if (string.IsNullOrEmpty(m_lastAuthenticatedDN))
                throw new InvalidOperationException("No authenticated user.");
            if (m_encryptionMethod == Settings.EncryptionMethod.NO_ENCRYPTION)
                m_logger.Warn("The Password Modify operation sends the password over an unencrypted connection.");

            // the connection is bound as the user, so the identity can be left out
            ExtendedRequest req = new ExtendedRequest(LdapExtensions.PasswordModifyOid,
                LdapExtensions.EncodePasswordModify(null, oldPassword, newPassword));
            ExtendedResponse resp = (ExtendedResponse)m_conn.SendRequest(req);
            if (resp.ResultCode != ResultCode.Success)
                throw new DirectoryOperationException(resp);
        }

        public void Dispose()
        {
            this.Close();
        }

        /// <summary>
        /// Attempt to authenticate the user by binding to the LDAP server.
        /// </summary>
        /// <returns></returns>
        public BooleanResult Authenticate(string uname, string password)
        {
            // Check for empty password.  If configured to do so, we fail on 
            // empty passwords.
            bool allowEmpty = Settings.Store.AllowEmptyPasswords;
            if (!allowEmpty && string.IsNullOrEmpty(password))
            {
                m_logger.Info("Authentication failed due to empty password.");
                return new BooleanResult { Success = false, Message = "Authentication failed due to empty password." };
            }

            // Get the user's DN
            string userDN = GetUserDN(uname);

            // If we've got a userDN, attempt to authenticate the user
            if (userDN != null)
            {
                // Attempt to bind with the user's LDAP credentials
                m_logger.DebugFormat("Attempting to bind with DN {0}", userDN);
                NetworkCredential ldapCredential = new NetworkCredential(userDN, password);

                try
                {
                    this.Bind(ldapCredential);
                }
                catch (LdapException e)
                {
                    // 49 is invalid credentials
                    if (e.ErrorCode == 49)
                    {
                        m_logger.ErrorFormat("LDAP bind failed: invalid credentials.");
                        if (m_adMessages)
                        {
                            string detail = LdapExtensions.DescribeAdError(e.ServerErrorMessage);
                            if (detail != null)
                                return new BooleanResult { Success = false, Message = detail };
                        }
                        return new BooleanResult { Success = false, Message = "Authentication via LDAP failed. Invalid credentials." };
                    }

                    // Let caller handle other kinds of exceptions
                    throw;
                }

                // If we get here, the authentication was successful, we're done!
                m_logger.DebugFormat("LDAP DN {0} successfully bound to server, return success", ldapCredential.UserName);
                m_lastAuthenticatedDN = userDN;
                return new BooleanResult { Success = true };
            } // end if(userDN != null)
            else
            {
                m_logger.ErrorFormat("Unable to determine DN for: {0}", uname);
                return new BooleanResult { Success = false, Message = "Unable to determine the user's LDAP DN for authentication." };
            }
        }

        // DN of the user of the last successful Authenticate() call
        private string m_lastAuthenticatedDN = null;

        /// <summary>
        /// UserInformation properties that can be filled from LDAP attributes
        /// (attribute converter, ported from the pGina fork).
        /// </summary>
        public static readonly string[] ConvertibleProperties = new string[] {
            "Fullname",
            "Email",
            "LoginScript",
            "usri4_max_storage",
            "usri4_profile",
            "usri4_home_dir_drive",
            "usri4_home_dir",
            "pgSMB_Filename",
            "pgSMB_SMBshare",
            "script_authe_sys",
            "script_autho_sys",
            "script_gateway_sys",
            "script_notification_sys",
            "script_notification_usr",
            "script_changepwd_sys",
            "script_changepwd_usr"
        };

        /// <summary>
        /// Copy LDAP attributes of the authenticated user into UserInformation properties
        /// as configured in the "AttribConv" setting ("Property\tattribute" entries).
        /// Must be called right after a successful Authenticate(), while the connection is
        /// still bound as the user.  Errors are logged and ignored.
        /// </summary>
        public void ConvertAttributes(UserInformation userInfo)
        {
            if (userInfo == null || string.IsNullOrEmpty(m_lastAuthenticatedDN))
                return;

            try
            {
                string[] attribConv = Settings.Store.AttribConv;
                Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.CurrentCultureIgnoreCase);
                foreach (string entry in attribConv)
                {
                    string[] parts = entry.Split(new char[] { '\t' }, 2);
                    if (parts.Length != 2)
                        continue;
                    string property = parts[0].Trim();
                    string attribute = parts[1].Trim();
                    if (property.Length == 0 || attribute.Length == 0)
                        continue;
                    if (!ConvertibleProperties.Contains(property, StringComparer.CurrentCultureIgnoreCase))
                    {
                        m_logger.ErrorFormat("Attribute converter: {0} is not a supported property", property);
                        continue;
                    }
                    map[property] = attribute;
                }
                if (map.Count == 0)
                    return;

                SearchRequest req = new SearchRequest(m_lastAuthenticatedDN, "(objectClass=*)", SearchScope.Base, map.Values.Distinct().ToArray());
                SearchResponse resp = (SearchResponse)m_conn.SendRequest(req);
                if (resp.Entries.Count == 0)
                    return;
                SearchResultEntry userEntry = resp.Entries[0];

                foreach (KeyValuePair<string, string> pair in map)
                {
                    DirectoryAttribute attrib = userEntry.Attributes[pair.Value];
                    if (attrib == null || attrib.Count == 0)
                    {
                        m_logger.DebugFormat("Attribute converter: {0} has no attribute {1}", m_lastAuthenticatedDN, pair.Value);
                        continue;
                    }

                    string value = (string)attrib.GetValues(typeof(string))[0];
                    System.Reflection.PropertyInfo prop = typeof(UserInformation).GetProperty(pair.Key,
                        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.IgnoreCase);
                    if (prop == null)
                        continue;

                    try
                    {
                        object converted = Convert.ChangeType(value, prop.PropertyType, System.Globalization.CultureInfo.InvariantCulture);
                        prop.SetValue(userInfo, converted, null);
                        m_logger.DebugFormat("Attribute converter: {0} = {1} ({2})", prop.Name, value, pair.Value);
                    }
                    catch (Exception e)
                    {
                        m_logger.ErrorFormat("Attribute converter: can't convert {0}={1} to {2}: {3}", pair.Value, value, prop.Name, e.Message);
                    }
                }
            }
            catch (Exception e)
            {
                m_logger.ErrorFormat("Attribute converter failed: {0}", e.Message);
            }
        }

        public string GetUserDN(string uname)
        {
            bool doSearch = Settings.Store.DoSearch;
            if (!doSearch)
            {
                return CreateUserDN(uname);
            }
            else
            {
                return FindUserDN(uname);
            }
        }

        /// <summary>
        /// Attempts to find the DN for the user by searching a set of LDAP trees.
        /// The base DN for each of the trees is retrieved from Settings.Store.SearchContexts.
        /// The search filter is taken from Settings.Store.SearchFilter.  If all
        /// searches fail, this method returns null.
        /// </summary>
        /// <returns>The DN of the first object found, or null if searches fail.</returns>
        private string FindUserDN(string uname)
        {
            // Attempt to bind in order to do the search
            this.BindForSearch();

            string filter = CreateSearchFilter(uname);

            m_logger.DebugFormat("Searching for DN using filter {0}", filter);
            string[] contexts = Settings.Store.SearchContexts;
            foreach (string context in contexts)
            {
                m_logger.DebugFormat("Searching context {0}", context);
                string dn = null;
                try
                {
                    dn = this.FindFirstDN(context, filter);
                }
                catch (DirectoryOperationException e)
                {
                    m_logger.ErrorFormat("DirectoryOperationException: {0}", e.Message);
                }
                if (dn != null)
                {
                    m_logger.DebugFormat("Found DN: {0}", dn);
                    return dn;
                }
            }

            m_logger.DebugFormat("No DN found in any of the contexts.");
            return null;
        }

        /// <summary>
        /// This generates the DN for the user assuming that a pattern has
        /// been provided.  This assumes that Settings.Store.DnPattern has
        /// a valid DN pattern.
        /// </summary>
        /// <returns>A DN that can be used for binding with LDAP server.</returns>
        private string CreateUserDN(string uname)
        {
            string result = Settings.Store.DnPattern;
            if (m_escape)
                return LdapExtensions.FillDnPattern(result, uname);

            // Replace the username
            result = Regex.Replace(result, @"\%u", uname);

            return result;
        }

        /// <summary>
        /// This generates the search filter to be used when searching for the DN
        /// </summary>
        /// <returns>A search filter.</returns>
        private string CreateSearchFilter(string uname)
        {
            string result = Settings.Store.SearchFilter;
            if (m_escape)
                return LdapExtensions.FillSearchFilter(result, uname);

            // Replace the username
            result = Regex.Replace(result, @"\%u", uname);

            return result;
        }

        public void SetUserAttribute(string uname, string attribute, string value)
        {
            string userDN = this.GetUserDN(uname);

            DirectoryAttributeModification mod = new DirectoryAttributeModification
            {
                Name = attribute,
                Operation = DirectoryAttributeOperation.Replace
            };
            mod.Add(value);

            ModifyRequest req = new ModifyRequest(userDN);
            req.Modifications.Add(mod);

            m_conn.SendRequest(req);
        }
    }
}
