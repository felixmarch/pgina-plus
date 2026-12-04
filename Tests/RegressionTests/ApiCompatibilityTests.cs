using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace pGina.RegressionTests
{
    /// <summary>
    /// Plugins built for pGina 3.x must keep working: compares the public API of
    /// Abstractions, pGina.Shared and pGina.Core (types, members, enum values) with
    /// Tests\api-baseline.txt and checks the plugin API (assembly) version.
    ///
    /// * Something in the baseline is missing  -> plugins may break: fix the code.
    /// * New public API not in the baseline    -> run with --update-api-baseline and
    ///   commit the baseline, so the new API is protected from now on.
    /// </summary>
    static class ApiCompatibilityTests
    {
        public const string PluginApiVersion = "3.2.4.1";
        static readonly string[] Assemblies = { "Abstractions.dll", "pGina.Shared.dll", "pGina.Core.dll" };
        const string BaselineFile = @"Tests\api-baseline.txt";

        public static void Run(TestRunner t, bool updateBaseline)
        {
            SortedSet<string> current = new SortedSet<string>(StringComparer.Ordinal);
            foreach (string file in Assemblies)
            {
                Assembly a = Program.LoadCore(file);
                t.Equal(file + " assembly version (plugin API)", PluginApiVersion, a.GetName().Version.ToString());
                foreach (string line in Describe(a))
                    current.Add(file + " | " + line);
            }

            string baselinePath = Program.RepoPath(BaselineFile);
            HashSet<string> baseline = new HashSet<string>(StringComparer.Ordinal);
            if (File.Exists(baselinePath))
            {
                foreach (string line in File.ReadAllLines(baselinePath))
                    if (line.Length > 0 && !line.StartsWith("#")) baseline.Add(line);
            }

            List<string> missing = baseline.Where(x => !current.Contains(x)).OrderBy(x => x, StringComparer.Ordinal).ToList();
            List<string> added = current.Where(x => !baseline.Contains(x)).ToList();

            t.Info(string.Format("{0} public API items, baseline {1}", current.Count, baseline.Count));

            if (missing.Count == 0)
                t.Pass("everything in the baseline still exists");
            else
                foreach (string m in missing)
                    t.Fail("removed or changed public API (breaks plugins)", m);

            if (updateBaseline)
            {
                StringBuilder sb = new StringBuilder();
                sb.Append("# Public API of Abstractions, pGina.Shared and pGina.Core that plugins may use.\n");
                sb.Append("# Checked by Tests\\RegressionTests (msbuild pGinaBuild.msbuild.xml /t:Test).\n");
                sb.Append("# Never remove or change a line: that breaks plugins. Regenerate after adding\n");
                sb.Append("# public API with: Tests\\bin\\pGina.RegressionTests.exe --update-api-baseline\n");
                foreach (string line in current) sb.Append(line).Append('\n');
                File.WriteAllText(baselinePath, sb.ToString(), new UTF8Encoding(false));
                t.Info(string.Format("baseline written: {0} ({1} added)", baselinePath, added.Count));
            }
            else if (added.Count == 0)
            {
                t.Pass("baseline is up to date");
            }
            else
            {
                foreach (string a in added.Take(50))
                    t.Info("new: " + a);
                t.Fail("public API not in the baseline",
                    string.Format("{0} new item(s). If they are intended, run Tests\\bin\\pGina.RegressionTests.exe --update-api-baseline and commit {1}",
                        added.Count, BaselineFile));
            }
        }

        /// <summary>One line per public type, base type, interface, member and enum value.</summary>
        static IEnumerable<string> Describe(Assembly a)
        {
            Type[] types;
            try { types = a.GetTypes(); }
            catch (ReflectionTypeLoadException e) { types = e.Types.Where(x => x != null).ToArray(); }

            foreach (Type type in types.Where(IsVisible))
            {
                string name = type.FullName;
                yield return "type " + name + " " + Kind(type);
                if (type.BaseType != null && type.BaseType != typeof(object) && !type.IsEnum && !type.IsValueType)
                    yield return "base " + name + " : " + type.BaseType.FullName;
                foreach (Type itf in type.GetInterfaces().Where(IsVisible))
                    yield return "implements " + name + " : " + itf.FullName;

                if (type.IsEnum)
                {
                    foreach (string n in Enum.GetNames(type))
                        yield return string.Format("enum {0}.{1} = {2}", name, n,
                            Convert.ToInt64(Enum.Parse(type, n)));
                    continue;
                }

                const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
                foreach (MemberInfo m in type.GetMembers(flags))
                {
                    if (m is Type) continue; // nested types are listed on their own
                    string text = m.MemberType + " " + m;
                    MethodBase method = m as MethodBase;
                    if (method != null)
                    {
                        if (method.IsStatic) text = "static " + text;
                        if (method.IsAbstract) text = "abstract " + text;
                        else if (method.IsVirtual && !method.IsFinal) text = "virtual " + text;
                    }
                    FieldInfo field = m as FieldInfo;
                    if (field != null)
                    {
                        if (field.IsStatic) text = "static " + text;
                        if (field.IsLiteral) text += " = " + field.GetRawConstantValue();
                        else if (field.IsInitOnly) text = "readonly " + text;
                    }
                    yield return "member " + name + " :: " + text;
                }
            }
        }

        static bool IsVisible(Type t)
        {
            // public types, and public nested types of public types
            while (t.IsNested)
            {
                if (!t.IsNestedPublic) return false;
                t = t.DeclaringType;
            }
            return t.IsPublic;
        }

        static string Kind(Type t)
        {
            if (t.IsEnum) return "enum";
            if (t.IsInterface) return "interface";
            if (t.IsValueType) return "struct";
            if (t.IsAbstract && t.IsSealed) return "static class";
            if (t.IsAbstract) return "abstract class";
            if (t.IsSealed) return "sealed class";
            return "class";
        }
    }
}
