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
using System.Linq;
using System.Reflection;

namespace pGina.Core
{
    /// <summary>
    /// Product name and version of pGina Plus.
    /// The assembly version stays at the plugin API version of the original pGina
    /// (3.2.4.1); the product version comes from AssemblyInformationalVersion.
    /// </summary>
    public static class ProductInfo
    {
        public static string Name
        {
            get
            {
                AssemblyProductAttribute attr = typeof(ProductInfo).Assembly.GetCustomAttributes(typeof(AssemblyProductAttribute), false).OfType<AssemblyProductAttribute>().FirstOrDefault();
                return (attr == null) ? "pGina Plus" : attr.Product;
            }
        }

        public static string Version
        {
            get
            {
                AssemblyInformationalVersionAttribute attr = typeof(ProductInfo).Assembly.GetCustomAttributes(typeof(AssemblyInformationalVersionAttribute), false).OfType<AssemblyInformationalVersionAttribute>().FirstOrDefault();
                return (attr == null) ? typeof(ProductInfo).Assembly.GetName().Version.ToString() : attr.InformationalVersion;
            }
        }

        /// <summary>
        /// Version of the plugin API (assembly version), compatible with pGina 3.x
        /// </summary>
        public static string PluginApiVersion
        {
            get { return typeof(ProductInfo).Assembly.GetName().Version.ToString(); }
        }

        /// <summary>
        /// e.g. "pGina Plus 1.0.0"
        /// </summary>
        public static string FullName
        {
            get { return string.Format("{0} {1}", Name, Version); }
        }
    }
}
