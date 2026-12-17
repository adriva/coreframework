using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace Adriva.Common.Core
{
    public static partial class ReflectionHelpers
    {
        [GeneratedRegex(@"^(?<classTypeName>\w+.*)::(?<methodName>\w+.*)\((?<parameters>.*)\)$", RegexOptions.IgnoreCase)]
        private static partial Regex GetMethodMonikerRegex();

        // Flag matching: flags of the same kind are alternatives (Public | NonPublic = either visibility,
        // Instance | Static = either scope, Class | Primitive = either kind); flags of different kinds must all match.
        // ClrMemberFlags.None matches everything.

        private static bool MatchesScope(ClrMemberFlags flags, bool isStatic)
        {
            bool wantsInstance = flags.HasFlag(ClrMemberFlags.Instance);
            bool wantsStatic = flags.HasFlag(ClrMemberFlags.Static);
            if (!wantsInstance && !wantsStatic) return true;
            return (wantsInstance && !isStatic) || (wantsStatic && isStatic);
        }

        private static bool MatchesVisibility(ClrMemberFlags flags, bool isPublic, bool isNonPublic)
        {
            bool wantsPublic = flags.HasFlag(ClrMemberFlags.Public);
            bool wantsNonPublic = flags.HasFlag(ClrMemberFlags.NonPublic);
            if (!wantsPublic && !wantsNonPublic) return true;
            return (wantsPublic && isPublic) || (wantsNonPublic && isNonPublic);
        }

        private static bool MatchesFlags(MethodInfo method, ClrMemberFlags flags)
        {
            return ReflectionHelpers.MatchesScope(flags, method.IsStatic)
                && ReflectionHelpers.MatchesVisibility(flags, method.IsPublic, !method.IsPublic)
                && (!flags.HasFlag(ClrMemberFlags.SpecialName) || method.IsSpecialName);
        }

        private static bool MatchesFlags(FieldInfo field, ClrMemberFlags flags)
        {
            return ReflectionHelpers.MatchesScope(flags, field.IsStatic)
                && ReflectionHelpers.MatchesVisibility(flags, field.IsPublic, !field.IsPublic)
                && (!flags.HasFlag(ClrMemberFlags.SpecialName) || field.IsSpecialName)
                && (!flags.HasFlag(ClrMemberFlags.Constant) || field.IsLiteral);
        }

        private static bool MatchesFlags(Type type, ClrMemberFlags flags)
        {
            bool wantsClass = flags.HasFlag(ClrMemberFlags.Class);
            bool wantsPrimitive = flags.HasFlag(ClrMemberFlags.Primitive);
            bool kindMatches = (!wantsClass && !wantsPrimitive) || (wantsClass && type.IsClass) || (wantsPrimitive && type.IsPrimitive);

            return kindMatches
                && (!flags.HasFlag(ClrMemberFlags.Concrete) || !type.IsAbstract)
                && ReflectionHelpers.MatchesVisibility(flags, type.IsPublic, type.IsNotPublic)
                && (!flags.HasFlag(ClrMemberFlags.SpecialName) || type.IsSpecialName)
                && (!flags.HasFlag(ClrMemberFlags.NotSpecialName) || !type.IsSpecialName);
        }

        public static IEnumerable<Type> FindTypes(Func<Assembly, bool> assemblyPredicate, Func<Type, bool> typePredicate, AppDomain appDomain = null)
        {
            if (null == appDomain) appDomain = AppDomain.CurrentDomain;
            ArgumentNullException.ThrowIfNull(typePredicate);

            return from assembly in appDomain.GetAssemblies().Where(a => assemblyPredicate(a))
                   from type in assembly.GetTypes()
                   where typePredicate(type)
                   select type;
        }

        public static IEnumerable<Type> FindTypes(Func<Type, bool> predicate, AppDomain appDomain = null)
        {
            if (null == appDomain) appDomain = AppDomain.CurrentDomain;
            ArgumentNullException.ThrowIfNull(predicate);

            return from assembly in appDomain.GetAssemblies()
                   from type in assembly.GetTypes()
                   where predicate(type)
                   select type;
        }

        public static IEnumerable<Type> FindTypes<TBase>(string classNameSuffix = null, ClrMemberFlags typeFlags = ClrMemberFlags.Class)
        {
            Type typeOfTBase = typeof(TBase);

            return ReflectionHelpers.FindTypes(t =>
            {
                return ReflectionHelpers.MatchesFlags(t, typeFlags)
                && typeOfTBase.IsAssignableFrom(t)
                &&
                (
                    string.IsNullOrWhiteSpace(classNameSuffix)
                    || t.Name.EndsWith(classNameSuffix, StringComparison.OrdinalIgnoreCase)
                    );
            });
        }

        public static string GetNormalizedName(this Type type, bool ignoreNamespace = false)
        {
            static string GetTypeName(Type target, bool withoutNamespace)
            {
                return withoutNamespace ? target.Name : target.FullName;
            }

            ArgumentNullException.ThrowIfNull(type);

            if (type.IsArray)
            {
                return string.Concat(ReflectionHelpers.GetNormalizedName(type.GetElementType(), ignoreNamespace), "[]");
            }

            if (type.IsGenericType)
            {
                var genericTypeDefinition = type.GetGenericTypeDefinition();
                string genericTypeName = GetTypeName(genericTypeDefinition, ignoreNamespace);
                return string.Format(
                    "{0}<{1}>",
                    genericTypeName.Substring(0, genericTypeName.LastIndexOf("`", StringComparison.InvariantCulture)),
                    string.Join(",", type.GetGenericArguments().Select(t => GetNormalizedName(t, ignoreNamespace))));
            }

            return GetTypeName(type, ignoreNamespace);
        }

        public static string GetNormalizedName(this MethodInfo methodInfo)
        {
            ArgumentNullException.ThrowIfNull(methodInfo);

            StringBuilder buffer = new StringBuilder();
            buffer.Append(methodInfo.Name);

            if (methodInfo.IsGenericMethod)
            {
                buffer.Append("<");
                Type[] genericMethodArguments = methodInfo.GetGenericArguments();
                buffer.AppendJoin(",", genericMethodArguments.Select(x => GetNormalizedName(x)));
                buffer.Append(">");
            }

            buffer.Append("(");

            ParameterInfo[] parameters = methodInfo.GetParameters();

            if (null != parameters)
            {
                buffer.AppendJoin(",", parameters.Select(x => GetNormalizedName(x.ParameterType)));
            }

            buffer.Append(")");

            return buffer.ToString();
        }

        public static IEnumerable<MethodInfo> FindMethods(this Type type, ClrMemberFlags methodFlags = ClrMemberFlags.None)
        {
            ArgumentNullException.ThrowIfNull(type);

            return from m in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance)
                   where ReflectionHelpers.MatchesFlags(m, methodFlags)
                   select m;
        }

        public static IEnumerable<MethodInfo> FindMethods(this Type type, Func<MethodInfo, bool> predicate, ClrMemberFlags methodFlags = ClrMemberFlags.None)
        {
            ArgumentNullException.ThrowIfNull(type);
            ArgumentNullException.ThrowIfNull(predicate);

            return from m in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance)
                   where ReflectionHelpers.MatchesFlags(m, methodFlags) && predicate(m)
                   select m;
        }

        public static MethodInfo FindMethod(this Type ownerType, string methodName, ClrMemberFlags methodFlags, params Type[] argumentTypes)
        {
            ArgumentNullException.ThrowIfNull(ownerType);
            if (string.IsNullOrWhiteSpace(methodName)) throw new ArgumentNullException(nameof(methodName));

            BindingFlags bindingFlags = BindingFlags.Default;

            if (methodFlags.HasFlag(ClrMemberFlags.Instance)) bindingFlags |= BindingFlags.Instance;
            if (methodFlags.HasFlag(ClrMemberFlags.Static)) bindingFlags |= BindingFlags.Static;
            if (methodFlags.HasFlag(ClrMemberFlags.Public)) bindingFlags |= BindingFlags.Public;
            if (methodFlags.HasFlag(ClrMemberFlags.NonPublic)) bindingFlags |= BindingFlags.NonPublic;

            return ownerType.GetMethods(bindingFlags)
                .Where(x => 0 == string.Compare(x.Name, methodName, StringComparison.OrdinalIgnoreCase))
                .FirstOrDefault(x =>
                {
                    var methodParameters = x.GetParameters();
                    if (null == argumentTypes || 0 == argumentTypes.Length) return 0 == methodParameters.Length;
                    else
                    {
                        if (argumentTypes.Length != methodParameters.Length) return false;

                        for (int loop = 0; loop < methodParameters.Length; loop++)
                        {
                            if (!methodParameters[loop].ParameterType.IsAssignableFrom(argumentTypes[loop]))
                            {
                                return false;
                            }
                        }
                    }

                    return true;
                });

        }

        // moniker = Name.Space.Type::MethodName(@param1Type ...)
        public static MethodInfo FindMethod(string methodMoniker, ClrMemberFlags methodFlags)
        {
            if (string.IsNullOrWhiteSpace(methodMoniker)) throw new ArgumentNullException(nameof(methodMoniker));

            var matches = ReflectionHelpers.GetMethodMonikerRegex().Matches(methodMoniker);

            string classTypeName = null, methodName = null;
            List<string> paramterTypes = new List<string>();

            if (null != matches && 0 < matches.Count)
            {
                foreach (Match match in matches)
                {
                    if (match.Success)
                    {
                        if (null == classTypeName)
                        {
                            var group = match.Groups["classTypeName"];
                            if (null != group && group.Success)
                            {
                                classTypeName = group.Value.Trim();
                            }
                        }

                        if (null == methodName)
                        {
                            var group = match.Groups["methodName"];
                            if (null != group && group.Success)
                            {
                                methodName = group.Value.Trim();
                            }
                        }

                        {
                            var group = match.Groups["parameters"];
                            if (null != group && group.Success)
                            {
                                paramterTypes.AddRange(group.Value.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()));
                            }
                        }
                    }
                }
            }

            Type classType = Type.GetType(classTypeName, false, true);

            StringBuilder buffer = new StringBuilder();
            buffer.Append(methodName);
            buffer.Append("(");
            buffer.AppendJoin(",", paramterTypes);
            buffer.Append(")");

            if (null == classType) throw new TypeLoadException($"Could not find or load the specified type '{classTypeName}'.");

            try
            {
                return classType.FindMethods(methodFlags).Where(m =>
                    paramterTypes.Count == m.GetParameters().Count()
                    && 0 == string.Compare(m.GetNormalizedName(), buffer.ToString(), StringComparison.OrdinalIgnoreCase)
                ).Single();
            }
            catch (InvalidOperationException innerException)
            {
                throw new InvalidOperationException($"Could not find method '{methodName}' matching the given signature. Have you forgotten to fully qualify all type names in the Namespace.TypeName format?", innerException);
            }
        }

        public static IEnumerable<FieldInfo> FindFields(this Type type, Func<FieldInfo, bool> predicate, ClrMemberFlags fieldFlags = ClrMemberFlags.None)
        {
            ArgumentNullException.ThrowIfNull(type);
            ArgumentNullException.ThrowIfNull(predicate);

            return from f in type.GetFields()
                   where ReflectionHelpers.MatchesFlags(f, fieldFlags) && predicate(f)
                   select f;
        }

        public static IEnumerable<FieldInfo> FindFields<TFieldType>(this Type type, bool includeInheritedTypes = false, ClrMemberFlags fieldFlags = ClrMemberFlags.None)
        {
            Type typeOfField = typeof(TFieldType);
            return type.FindFields(f =>
            {
                if (includeInheritedTypes)
                {
                    return typeOfField.IsAssignableFrom(f.FieldType);
                }
                else
                {
                    return typeOfField.Equals(f.FieldType);
                }
            }, fieldFlags);
        }

        public static IEnumerable<PropertyInfo> FindProperties(this Type type, Func<PropertyInfo, bool> predicate, ClrMemberFlags propertyFlags = ClrMemberFlags.Public | ClrMemberFlags.Instance)
        {
            ArgumentNullException.ThrowIfNull(type);
            ArgumentNullException.ThrowIfNull(predicate);

            BindingFlags bindingFlags = BindingFlags.IgnoreCase;

            bindingFlags |= propertyFlags.HasFlag(ClrMemberFlags.Static) ? BindingFlags.Static : bindingFlags;
            bindingFlags |= propertyFlags.HasFlag(ClrMemberFlags.Instance) ? BindingFlags.Instance : bindingFlags;
            bindingFlags |= propertyFlags.HasFlag(ClrMemberFlags.NonPublic) ? BindingFlags.NonPublic : bindingFlags;
            bindingFlags |= propertyFlags.HasFlag(ClrMemberFlags.Public) ? BindingFlags.Public : bindingFlags;

            return type.GetProperties(bindingFlags).Where(predicate);
        }

        public static void InvokeMethods(IEnumerable<MethodInfo> methods, object instance, params object[] arguments)
        {
            if (null == methods) return;

            foreach (var method in methods)
            {
                method.Invoke(instance, arguments);
            }
        }
    }
}
