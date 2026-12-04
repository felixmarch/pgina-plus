using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace pGina.RegressionTests
{
    /// <summary>
    /// Every plugin is built, loads against the freshly built core, implements all
    /// methods of its plugin interfaces, and still offers the same plugin stages.
    /// The plugins are not instantiated (their constructors read the registry).
    /// </summary>
    static class PluginLoadTests
    {
        // plugin DLL -> pGina.Shared.Interfaces it implements (without IPluginBase), sorted
        static readonly Dictionary<string, string> Expected = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            // Plugins\Core
            { "pGina.Plugin.DriveMapper.dll",        "IPluginConfiguration,IPluginEventNotifications" },
            { "pGina.Plugin.Ldap.dll",               "IPluginAuthentication,IPluginAuthenticationGateway,IPluginAuthorization,IPluginChangePassword,IPluginConfiguration,IStatefulPlugin" },
            { "pGina.Plugin.LocalMachine.dll",       "IPluginAuthentication,IPluginAuthenticationGateway,IPluginAuthorization,IPluginChangePassword,IPluginConfiguration,IPluginEventNotifications" },
            { "pGina.Plugin.MySQLAuth.dll",          "IPluginAuthentication,IPluginAuthenticationGateway,IPluginAuthorization,IPluginConfiguration" },
            { "pGina.Plugin.MySqlLogger.dll",        "IPluginConfiguration,IPluginEventNotifications" },
            { "pGina.Plugin.Sample.dll",             "IPluginAuthentication,IPluginChangePassword,IPluginConfiguration" },
            { "pGina.Plugin.SessionLimit.dll",       "IPluginConfiguration,IPluginEventNotifications" },
            { "pGina.Plugin.SingleUser.dll",         "IPluginAuthenticationGateway,IPluginConfiguration" },
            // Plugins\Contrib
            { "pGina.Plugin.Email.dll",              "IPluginAuthentication,IPluginConfiguration" },
            { "pGina.Plugin.HttpAuth.dll",           "IPluginAuthentication,IPluginAuthenticationGateway,IPluginChangePassword,IPluginConfiguration" },
            { "pGina.Plugin.Kerberos.dll",           "IPluginAuthentication,IPluginConfiguration" },
            { "pGina.Plugin.MultiEmail.dll",         "IPluginAuthentication,IPluginConfiguration" },
            { "pGina.Plugin.pgSMB2.dll",             "IPluginAuthenticationGateway,IPluginConfiguration,IPluginEventNotifications,IPluginLogoffRequestAddTime" },
            { "pGina.Plugin.RADIUSPlugin.dll",       "IPluginAuthentication,IPluginConfiguration,IPluginEventNotifications" },
            { "pGina.Plugin.scripting.dll",          "IPluginAuthentication,IPluginAuthenticationGateway,IPluginAuthorization,IPluginChangePassword,IPluginConfiguration,IPluginEventNotifications,IPluginLogoffRequestAddTime" },
            { "pGina.Plugin.SingleUserSwitcher.dll", "IPluginAuthenticationGateway,IPluginConfiguration" },
            { "pGina.Plugin.SSHAuth.dll",            "IPluginAuthentication,IPluginConfiguration" },
            { "pGina.Plugin.UsernameMod.dll",        "IPluginAuthentication,IPluginAuthenticationGateway,IPluginAuthorization,IPluginConfiguration" },
        };

        // Native helpers of plugins: file -> PE machine type
        static readonly Dictionary<string, ushort> NativeFiles = new Dictionary<string, ushort>
        {
            { @"Plugins\Contrib\bin\authdll.dll", PeFile.I386 },      // Kerberos, 32 bit
            { @"Plugins\Contrib\bin\authdllx64.dll", PeFile.Amd64 },  // Kerberos, 64 bit
            { @"Plugins\Contrib\bin\SSHAuthNative.dll", PeFile.I386 },      // SSHAuth, 32 bit
            { @"Plugins\Contrib\bin\SSHAuthNativex64.dll", PeFile.Amd64 },  // SSHAuth, 64 bit
        };

        public static void Run(TestRunner t)
        {
            Type pluginBase = Program.LoadCore("pGina.Shared.dll").GetType("pGina.Shared.Interfaces.IPluginBase", true);

            Dictionary<string, string> found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string dir in Program.PluginBins)
            {
                foreach (string file in Directory.GetFiles(dir, "pGina.Plugin.*.dll"))
                {
                    string name = Path.GetFileName(file);
                    try
                    {
                        Assembly a = Program.LoadPlugin(name);
                        Type[] types = a.GetTypes();
                        List<Type> plugins = types.Where(x => x.IsClass && x.IsPublic && !x.IsAbstract && pluginBase.IsAssignableFrom(x)).ToList();
                        if (plugins.Count != 1)
                        {
                            t.Fail(name, plugins.Count + " plugin classes, expected 1");
                            continue;
                        }
                        Type plugin = plugins[0];
                        // makes the runtime verify that every interface method is implemented
                        foreach (Type itf in plugin.GetInterfaces()) plugin.GetInterfaceMap(itf);
                        if (plugin.GetConstructor(Type.EmptyTypes) == null)
                        {
                            t.Fail(name, plugin.FullName + " has no public parameterless constructor (the service can't create it)");
                            continue;
                        }
                        found[name] = string.Join(",", plugin.GetInterfaces()
                            .Where(x => x.Namespace == "pGina.Shared.Interfaces" && x != pluginBase)
                            .Select(x => x.Name).OrderBy(x => x, StringComparer.Ordinal).ToArray());
                    }
                    catch (ReflectionTypeLoadException e)
                    {
                        t.Fail(name, string.Join(" | ", e.LoaderExceptions.Select(x => x.Message).Distinct().ToArray()));
                    }
                    catch (Exception e)
                    {
                        t.Fail(name, e.GetType().Name + ": " + e.Message);
                    }
                }
            }

            foreach (KeyValuePair<string, string> e in Expected)
            {
                string actual;
                if (!found.TryGetValue(e.Key, out actual))
                    t.Fail(e.Key, "plugin missing or failed to load");
                else
                    t.Equal(e.Key + " stages", e.Value, actual);
            }
            foreach (string extra in found.Keys.Where(k => !Expected.ContainsKey(k)))
                t.Fail(extra, "new plugin: add it to Tests\\RegressionTests\\PluginLoadTests.cs (stages: " + found[extra] + ")");

            foreach (KeyValuePair<string, ushort> n in NativeFiles)
            {
                string path = Program.RepoPath(n.Key);
                if (!File.Exists(path)) { t.Fail(n.Key, "not built"); continue; }
                t.Equal(n.Key + " machine type", PeFile.MachineName(n.Value), PeFile.MachineName(PeFile.Machine(path)));
            }
        }
    }

    static class PeFile
    {
        public const ushort I386 = 0x014c;
        public const ushort Amd64 = 0x8664;

        public static ushort Machine(string path)
        {
            using (BinaryReader r = new BinaryReader(File.OpenRead(path)))
            {
                r.BaseStream.Seek(0x3c, SeekOrigin.Begin);
                int pe = r.ReadInt32();
                r.BaseStream.Seek(pe, SeekOrigin.Begin);
                if (r.ReadUInt32() != 0x00004550) throw new InvalidDataException(path + " is not a PE file");
                return r.ReadUInt16();
            }
        }

        public static string MachineName(ushort machine)
        {
            switch (machine)
            {
                case I386: return "x86";
                case Amd64: return "x64";
                default: return "0x" + machine.ToString("x4");
            }
        }
    }
}
