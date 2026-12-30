using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Reflection.Emit;

namespace pGina.RegressionTests
{
    /// <summary>
    /// Small reflection helpers for the tests of the optional features.
    /// </summary>
    static class R
    {
        const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

        public static Type Core(string name) { return Program.LoadCore("pGina.Core.dll").GetType("pGina.Core." + name, true); }
        public static Type Shared(string name) { return Program.LoadCore("pGina.Shared.dll").GetType("pGina.Shared." + name, true); }
        public static Type Plugin(string dll, string name) { return Program.LoadPlugin(dll).GetType(name, true); }

        public static object New(Type t, params object[] args)
        {
            ConstructorInfo c = t.GetConstructors(All).FirstOrDefault(x => !x.IsStatic && Fits(x, args));
            if (c == null) throw new MissingMethodException(t.FullName, ".ctor");
            return Unwrap(() => c.Invoke(args));
        }

        public static object Call(object target, string name, params object[] args)
        {
            Type t = target as Type ?? target.GetType();
            MethodInfo m = t.GetMethods(All).FirstOrDefault(x => x.Name == name && Fits(x, args));
            if (m == null) throw new MissingMethodException(t.FullName, name);
            return Unwrap(() => m.Invoke(target is Type ? null : target, args));
        }

        public static T Call<T>(object target, string name, params object[] args) { return (T)Call(target, name, args); }

        public static object Get(object target, string name)
        {
            Type t = target as Type ?? target.GetType();
            object o = target is Type ? null : target;
            FieldInfo f = t.GetField(name, All);
            if (f != null) return f.GetValue(o);
            PropertyInfo p = t.GetProperty(name, All);
            if (p == null) throw new MissingMemberException(t.FullName, name);
            return Unwrap(() => p.GetValue(o, null));
        }

        public static T Get<T>(object target, string name) { return (T)Get(target, name); }

        public static void Set(object target, string name, object value)
        {
            Type t = target as Type ?? target.GetType();
            object o = target is Type ? null : target;
            FieldInfo f = t.GetField(name, All);
            if (f != null) { f.SetValue(o, value); return; }
            PropertyInfo p = t.GetProperty(name, All);
            if (p == null) throw new MissingMemberException(t.FullName, name);
            Unwrap(() => { p.SetValue(o, value, null); return null; });
        }

        static bool Fits(MethodBase m, object[] args)
        {
            ParameterInfo[] ps = m.GetParameters();
            if (ps.Length != args.Length) return false;
            for (int i = 0; i < ps.Length; i++)
            {
                Type pt = ps[i].ParameterType.IsByRef ? ps[i].ParameterType.GetElementType() : ps[i].ParameterType;
                if (args[i] == null ? pt.IsValueType : !pt.IsInstanceOfType(args[i])) return false;
            }
            return true;
        }

        static object Unwrap(Func<object> f)
        {
            try { return f(); }
            catch (TargetInvocationException e)
            {
                if (e.InnerException == null) throw;
                throw new TargetInvocationException(e.InnerException.Message, e.InnerException);
            }
        }

        /// <summary>Returns the exception thrown by the action, or null.</summary>
        public static Exception Throws(Action a)
        {
            try { a(); return null; }
            catch (TargetInvocationException e) { return e.InnerException ?? e; }
            catch (Exception e) { return e; }
        }

        /// <summary>Adapts a function to a delegate type that is only known at runtime.</summary>
        public static Delegate Adapt(Type delegateType, Func<object[], object> f)
        {
            MethodInfo invoke = delegateType.GetMethod("Invoke");
            ParameterExpression[] ps = invoke.GetParameters().Select(p => Expression.Parameter(p.ParameterType)).ToArray();
            Expression args = Expression.NewArrayInit(typeof(object), ps.Select(p => (Expression)Expression.Convert(p, typeof(object))));
            Expression body = Expression.Invoke(Expression.Constant(f), args);
            if (invoke.ReturnType != typeof(void))
                body = Expression.Convert(body, invoke.ReturnType);
            return Expression.Lambda(delegateType, body, ps).Compile();
        }

        static ModuleBuilder s_module;
        static int s_count;

        /// <summary>
        /// Creates a class implementing the interfaces; every call goes to the handler
        /// with the method name and the arguments.
        /// </summary>
        public static object Implement(Type[] interfaces, Func<string, object[], object> handler)
        {
            if (s_module == null)
                s_module = AppDomain.CurrentDomain.DefineDynamicAssembly(new AssemblyName("FakePlugins"), AssemblyBuilderAccess.Run).DefineDynamicModule("FakePlugins");
            TypeBuilder tb = s_module.DefineType("Fake" + (s_count++), TypeAttributes.Public, typeof(object), interfaces);
            FieldBuilder field = tb.DefineField("Handler", typeof(Func<string, object[], object>), FieldAttributes.Public);
            MethodInfo invoke = typeof(Func<string, object[], object>).GetMethod("Invoke");

            foreach (MethodInfo m in interfaces.SelectMany(i => i.GetMethods().Concat(i.GetInterfaces().SelectMany(b => b.GetMethods()))).Distinct())
            {
                Type[] ps = m.GetParameters().Select(p => p.ParameterType).ToArray();
                MethodBuilder mb = tb.DefineMethod(m.Name, MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.Final | MethodAttributes.NewSlot, m.ReturnType, ps);
                ILGenerator il = mb.GetILGenerator();
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldfld, field);
                il.Emit(OpCodes.Ldstr, m.Name);
                il.Emit(OpCodes.Ldc_I4, ps.Length);
                il.Emit(OpCodes.Newarr, typeof(object));
                for (int i = 0; i < ps.Length; i++)
                {
                    il.Emit(OpCodes.Dup);
                    il.Emit(OpCodes.Ldc_I4, i);
                    il.Emit(OpCodes.Ldarg, (short)(i + 1));
                    if (ps[i].IsValueType) il.Emit(OpCodes.Box, ps[i]);
                    il.Emit(OpCodes.Stelem_Ref);
                }
                il.Emit(OpCodes.Callvirt, invoke);
                if (m.ReturnType == typeof(void)) il.Emit(OpCodes.Pop);
                else il.Emit(OpCodes.Unbox_Any, m.ReturnType);
                il.Emit(OpCodes.Ret);
                tb.DefineMethodOverride(mb, m);
            }
            Type type = tb.CreateType();
            object o = Activator.CreateInstance(type);
            type.GetField("Handler").SetValue(o, handler);
            return o;
        }

        public static string Hex(byte[] b) { return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant(); }
    }
}
