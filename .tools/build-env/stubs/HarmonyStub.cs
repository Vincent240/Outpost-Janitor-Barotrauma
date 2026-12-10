// Compile-time stand-ins for HarmonyX, used only to build a local reference assembly
// of the game's open source code (NuGet is unreachable in this build environment).
// Never shipped with the mod.
using System;
using System.Reflection;
namespace HarmonyLib
{
    public class Harmony
    {
        public Harmony(string id) { Id = id; }
        public string Id { get; }
        public MethodInfo Patch(MethodBase original, HarmonyMethod prefix = null, HarmonyMethod postfix = null, HarmonyMethod transpiler = null, HarmonyMethod finalizer = null) => null;
        public void PatchAll(Assembly assembly) { }
        public void PatchAll() { }
        public void UnpatchSelf() { }
        public void UnpatchAll(string harmonyID = null) { }
    }
    public class HarmonyMethod
    {
        public HarmonyMethod() { }
        public HarmonyMethod(MethodInfo method) { }
        public HarmonyMethod(Type type, string name, Type[] argumentTypes = null) { }
    }
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
    public class HarmonyPatch : Attribute
    {
        public HarmonyPatch() { }
        public HarmonyPatch(Type declaringType, string methodName) { }
    }
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name, Type[] parameters = null, Type[] generics = null) => null;
    }
}
namespace HarmonyLib
{
    public static class AccessToolsTypeExtensions
    {
        public static bool IsStatic(this Type type) => type.IsAbstract && type.IsSealed;
        public static bool IsStruct(this Type type) => type.IsValueType && !type.IsPrimitive && !type.IsEnum;
    }
}
