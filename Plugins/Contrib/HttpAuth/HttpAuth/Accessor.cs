using System;
using System.Collections.Generic;
using System.Net;
using System.IO;

using pGina.Shared.Types;
using log4net;
using System.Text;

namespace pGina.Plugin.HttpAuth
{
    public class HttpAccessor
    {
        private static Dictionary<string, UInfo> resps = new Dictionary<string, UInfo>();
        private static ILog m_logger = LogManager.GetLogger("HttpAuthAccessor");

        static HttpAccessor()
        {
        }

        public static BooleanResult getResponse(String uname, String pwd)
        {
            bool unavailable;
            return getResponse(uname, pwd, out unavailable);
        }

        /// <summary>
        /// true if the server could not be reached or a gateway in front of it reported
        /// that it is down.  Certificate errors and other HTTP errors don't count.
        /// </summary>
        internal static bool IsUnavailable(WebExceptionStatus status, int httpStatus)
        {
            switch (status)
            {
                case WebExceptionStatus.NameResolutionFailure:
                case WebExceptionStatus.ProxyNameResolutionFailure:
                case WebExceptionStatus.ConnectFailure:
                case WebExceptionStatus.Timeout:
                case WebExceptionStatus.ReceiveFailure:
                case WebExceptionStatus.SendFailure:
                case WebExceptionStatus.ConnectionClosed:
                case WebExceptionStatus.KeepAliveFailure:
                    return true;
                case WebExceptionStatus.ProtocolError:
                    return httpStatus == 502 || httpStatus == 503 || httpStatus == 504;
            }
            return false;
        }

        internal static BooleanResult getResponse(String uname, String pwd, out bool unavailable)
        {
            unavailable = false;
            try
            {
                // Create a request using a URL that can receive a post. 
                WebRequest request = WebRequest.Create(Settings.resolveSettings());
                // Set the Method property of the request to POST.
                request.Method = "POST";
                request.Timeout = 2000;
                // Create POST data and convert it to a byte array.
                string postData = "{\"username\":\"" + JsonEscape(uname) + "\",\"password\":\"" + JsonEscape(pwd) + "\"}";
                byte[] byteArray = Encoding.UTF8.GetBytes(postData);
                // Set the ContentType property of the WebRequest.
                request.ContentType = "application/json";
                // Set the ContentLength property of the WebRequest.
                request.ContentLength = byteArray.Length;

                using (Stream dataStream = request.GetRequestStream())
                {
                    dataStream.Write(byteArray, 0, byteArray.Length);
                }
    
                // Get the response.
                using (WebResponse response = request.GetResponse())
                {
                    using (Stream dataStream = response.GetResponseStream())
                    {
                        // Open the stream using a StreamReader for easy access.
                        using (StreamReader reader = new StreamReader(dataStream))
                        {
                            // Read the content.
                            string responseFromServer = reader.ReadToEnd();
                            // Display the content.
                            m_logger.InfoFormat("Response: {0}", responseFromServer);
                            // save it for later use
                            UInfo parsed = UInfo.parseResponse(responseFromServer);
                            lock (resps)
                            {
                                resps[uname] = parsed;
                            }

                            // The first line of the response explains why the user cannot
                            // log on, an empty line means there is no obstacle (see README.md).
                            if (!string.IsNullOrEmpty(parsed.whyCannotLogin) && parsed.whyCannotLogin.Trim().Length > 0)
                            {
                                return new BooleanResult() { Success = false, Message = parsed.whyCannotLogin.Trim() };
                            }
                        }
                    }
                }
                return new BooleanResult() { Success = true };
            }
            catch(WebException webx)
            {
                m_logger.ErrorFormat("Accessor.WebException: {0}", webx.Message);
                HttpWebResponse failed = webx.Response as HttpWebResponse;
                unavailable = IsUnavailable(webx.Status, failed == null ? 0 : (int)failed.StatusCode);

                using (HttpWebResponse res = (HttpWebResponse)webx.Response)
                {
                    if (res != null)
                    {
                        using (StreamReader resReader = new StreamReader(res.GetResponseStream()))
                        {
                            string responseBody = resReader.ReadLine();
                            if (!string.IsNullOrEmpty(responseBody))
                            {
                                return new BooleanResult() { Success = false, Message = responseBody };
                            }
                        }
                    }
                }

                return new BooleanResult() { Success = false, Message = webx.Message };
            }
            catch (Exception e)
            {
                // very bad scenario
                m_logger.ErrorFormat("Accessor.Exception: {0}", e.StackTrace);
                return new BooleanResult() { Success = false, Message = e.Message };
            }
            
        }

        public static BooleanResult getPwChangeResponse(String uname, String pwd, String old)
        {
            try
            {
                // Create a request using a URL that can receive a post. 
                WebRequest request = WebRequest.Create(Settings.resolveSettings());
                // Set the Method property of the request to POST.
                request.Method = "POST";
                request.Timeout = 2000;
                // Create POST data and convert it to a byte array.
                // note: the fork sent the new password as "old" as well
                string postData = "{\"username\":\"" + JsonEscape(uname) + "\",\"password\":\"" + JsonEscape(pwd) + "\",\"old\":\"" + JsonEscape(old) + "\"}";
                byte[] byteArray = Encoding.UTF8.GetBytes(postData);
                // Set the ContentType property of the WebRequest.
                request.ContentType = "application/json";
                // Set the ContentLength property of the WebRequest.
                request.ContentLength = byteArray.Length;

                using (Stream dataStream = request.GetRequestStream())
                {
                    dataStream.Write(byteArray, 0, byteArray.Length);
                }

                // Get the response.
                using (WebResponse response = request.GetResponse())
                {
                    using (Stream dataStream = response.GetResponseStream())
                    {
                        // Open the stream using a StreamReader for easy access.
                        using (StreamReader reader = new StreamReader(dataStream))
                        {
                            // Read the content.
                            string responseFromServer = reader.ReadToEnd();
                            // Display the content.
                            m_logger.InfoFormat("PWDCHResponse: {0}", responseFromServer);
                            return new BooleanResult() { Success = true, Message = responseFromServer };
                        }
                    }
                }
            }
            catch (WebException webx)
            {
                m_logger.ErrorFormat("PWDCHAccessor.WebException: {0}", webx.Message);

                using (HttpWebResponse res = (HttpWebResponse)webx.Response)
                {
                    if (res != null)
                    {
                        using (StreamReader resReader = new StreamReader(res.GetResponseStream()))
                        {
                            string responseBody = resReader.ReadLine();
                            if (!string.IsNullOrEmpty(responseBody))
                            {
                                return new BooleanResult() { Success = false, Message = responseBody };
                            }
                        }
                    }
                }

                return new BooleanResult() { Success = false, Message = webx.Message };
            }
            catch (Exception e)
            {
                // very bad scenario
                m_logger.ErrorFormat("PWDCHAccessor.Exception: {0}", e.StackTrace);
                return new BooleanResult() { Success = false, Message = e.Message };
            }

        }

        public static UInfo getUserInfo(String uname)
        {
            lock (resps)
            {
                UInfo info;
                return resps.TryGetValue(uname, out info) ? info : null;
            }
        }

        /// <summary>
        /// Escape a string for use inside a JSON string literal
        /// (the fork concatenated the raw values, which breaks on '"' and '\').
        /// </summary>
        private static string JsonEscape(string s)
        {
            if (s == null)
                return "";

            StringBuilder sb = new StringBuilder(s.Length + 8);
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ')
                            sb.AppendFormat("\\u{0:x4}", (int)c);
                        else
                            sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }
    }
}
