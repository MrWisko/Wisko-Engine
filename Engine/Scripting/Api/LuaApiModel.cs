using System.Reflection;
using System.Runtime.CompilerServices;
using Wisko.Engine.Gui;

namespace Wisko.Engine.Scripting.Api;

/// <summary>What a table in the model is.</summary>
public enum LuaApiTableKind
{
    /// <summary>A global table (Vector2, Tween, ...).</summary>
    Module,

    /// <summary>A kind of value scripts hold (handles: Tween, InputAction, ...; or a Lua value type).</summary>
    Type,

    /// <summary>Members added to a value kind the sandbox already has (GuiElement, ScriptObject).</summary>
    Extension
}

/// <summary>One parameter: its Lua name and type, whether it may be left out (and its default), its limits.</summary>
public sealed record LuaApiParameter(
    string Name,
    string LuaType,
    bool Optional,
    string? DefaultText,
    string Summary,
    double Min,
    double Max,
    int MaxLength,
    bool AllowNonFinite,
    Type ClrType,
    object? DefaultValue);

/// <summary>A function of a module, or a method of a type (<see cref="IsMethod"/>: called with a colon).</summary>
public sealed record LuaApiFunction(
    string Owner,
    string Name,
    bool IsMethod,
    string Summary,
    string Returns,
    IReadOnlyList<LuaApiParameter> Parameters,
    IReadOnlyList<string> ReturnTypes,
    IReadOnlyList<string> Examples,
    string? Errors,
    string Since,
    string? Deprecated,
    string? EventCallback,
    LuaImplementation Implementation,
    MethodInfo Method)
{
    /// <summary>"Owner.Name(a, b?)" or "Owner:Name(a)".</summary>
    public string Signature => $"{Owner}{(IsMethod ? ":" : ".")}{Name}({string.Join(", ", Parameters.Select(p => p.Optional ? p.Name + "?" : p.Name))})";

    /// <summary>How the function is named in messages: "Owner.Name" or "Owner:Name".</summary>
    public string DisplayName => $"{Owner}{(IsMethod ? ":" : ".")}{Name}";

    public bool IsEvent => EventCallback is not null;
}

/// <summary>A field of a module or type.</summary>
public sealed record LuaApiProperty(
    string Owner,
    string Name,
    string LuaType,
    bool ReadOnly,
    string Summary,
    string Category,
    double Min,
    double Max,
    bool Tweenable,
    bool HideInInspector,
    IReadOnlyList<string> Examples,
    string Since,
    string? Deprecated,
    LuaImplementation Implementation,
    PropertyInfo? Property,
    MethodInfo? Getter = null,
    MethodInfo? Setter = null)
{
    /// <summary>The C# type of the value.</summary>
    public Type ValueType => Property?.PropertyType ?? Getter!.ReturnType;

    /// <summary>A module's (static) property: no self.</summary>
    public bool IsStatic => Property is not null && (Property.GetMethod ?? Property.SetMethod)!.IsStatic;

    /// <summary>The type self must be (the declaring class, or the getter's first parameter).</summary>
    public Type SelfType => Property?.DeclaringType ?? Getter!.GetParameters()[0].ParameterType;
}

/// <summary>A module, a type, or an extension of an existing type.</summary>
public sealed record LuaApiTable(
    string Name,
    LuaApiTableKind Kind,
    string Summary,
    bool Extends,
    LuaImplementation Implementation,
    IReadOnlyList<LuaApiFunction> Functions,
    IReadOnlyList<LuaApiProperty> Properties,
    IReadOnlyList<string> Examples,
    string Since,
    Type ClrType);

/// <summary>An enum passed as strings.</summary>
public sealed record LuaApiEnum(string Name, string Summary, IReadOnlyList<(string Name, string Summary)> Values, string Since, Type ClrType);

/// <summary>A field of a [LuaStruct] table.</summary>
public sealed record LuaApiStructField(string Name, string LuaType, string Summary, double Min, double Max, PropertyInfo Property);

/// <summary>Plain data passed as a table.</summary>
public sealed record LuaApiStruct(string Name, string Summary, IReadOnlyList<LuaApiStructField> Fields, Type ClrType);

/// <summary>
/// The approved Lua API as data, built once per process from the types <see cref="LuaApiManifest"/> lists (reflection
/// over those types only, at startup; calls never use reflection). The binder binds it, the generators document it, the
/// editor completes from it, and tests compare it with the live sandbox. A member type the binder cannot convert is an
/// error here, so an unsupported signature fails the build's tests instead of a script at run time.
/// </summary>
public sealed class LuaApiModel
{
    private static readonly Lazy<LuaApiModel> CurrentModel = new(() => Build(LuaApiManifest.Tables, LuaApiManifest.Enums, LuaApiManifest.Structs));

    private readonly Dictionary<string, LuaApiTable> _tables;
    private readonly Dictionary<Type, LuaApiEnum> _enums;
    private readonly Dictionary<Type, LuaApiStruct> _structs;

    private LuaApiModel(List<LuaApiTable> tables, List<LuaApiEnum> enums, List<LuaApiStruct> structs)
    {
        Tables = tables;
        Enums = enums;
        Structs = structs;
        _tables = tables.ToDictionary(table => table.Kind == LuaApiTableKind.Extension ? "+" + table.Name + "/" + table.ClrType.Name : table.Name, StringComparer.Ordinal);
        _enums = enums.ToDictionary(e => e.ClrType);
        _structs = structs.ToDictionary(s => s.ClrType);
    }

    /// <summary>The engine's API (built on first use).</summary>
    public static LuaApiModel Current => CurrentModel.Value;

    /// <summary>Modules first, then types, then extensions; each sorted by name.</summary>
    public IReadOnlyList<LuaApiTable> Tables { get; }

    public IReadOnlyList<LuaApiEnum> Enums { get; }

    public IReadOnlyList<LuaApiStruct> Structs { get; }

    /// <summary>The module or type of this name (extensions are not found by name: see <see cref="ExtensionsOf"/>).</summary>
    public LuaApiTable? Find(string name) => _tables.GetValueOrDefault(name);

    /// <summary>Every extension of an existing value kind (e.g. "GuiElement").</summary>
    public IEnumerable<LuaApiTable> ExtensionsOf(string typeName) =>
        Tables.Where(table => table.Kind == LuaApiTableKind.Extension && table.Name == typeName);

    internal LuaApiEnum? EnumOf(Type type) => _enums.GetValueOrDefault(type);

    internal LuaApiStruct? StructOf(Type type) => _structs.GetValueOrDefault(type);

    /// <summary>Builds a model from explicit lists (tests build small ones; the engine's comes from the manifest).</summary>
    public static LuaApiModel Build(IEnumerable<Type> tableTypes, IEnumerable<Type> enumTypes, IEnumerable<Type> structTypes)
    {
        var enums = enumTypes.Select(ReadEnum).OrderBy(e => e.Name, StringComparer.Ordinal).ToList();
        var structTypeList = structTypes.ToList();
        var known = new KnownTypes(enums.ToDictionary(e => e.ClrType, e => e.Name), structTypeList.ToDictionary(t => t, t => t.GetCustomAttribute<LuaStructAttribute>()!.Name),
            tableTypes.Where(t => t.GetCustomAttribute<LuaTypeAttribute>() is not null).ToDictionary(t => t, t => t.GetCustomAttribute<LuaTypeAttribute>()!.Name));
        var structs = structTypeList.Select(t => ReadStruct(t, known)).OrderBy(s => s.Name, StringComparer.Ordinal).ToList();
        var tables = tableTypes.Select(t => ReadTable(t, known))
            .OrderBy(table => table.Kind)
            .ThenBy(table => table.Name, StringComparer.Ordinal)
            .ThenBy(table => table.ClrType.Name, StringComparer.Ordinal)
            .ToList();
        var duplicate = tables.Where(t => t.Kind != LuaApiTableKind.Extension).GroupBy(t => t.Name).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
        {
            throw new InvalidOperationException($"Lua API: two tables are named {duplicate.Key}");
        }

        return new LuaApiModel(tables, enums, structs);
    }

    /// <summary>The C# types the binder converts, by their Lua names.</summary>
    internal sealed record KnownTypes(Dictionary<Type, string> Enums, Dictionary<Type, string> Structs, Dictionary<Type, string> Handles);

    private static LuaApiEnum ReadEnum(Type type)
    {
        var attribute = type.GetCustomAttribute<LuaEnumAttribute>() ?? throw new InvalidOperationException($"Lua API: enum {type.Name} has no [LuaEnum]");
        var values = type.GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(field => (field.Name, field.GetCustomAttribute<LuaEnumValueAttribute>()?.Summary ?? string.Empty))
            .ToList();
        return new LuaApiEnum(attribute.Name, attribute.Summary, values, type.GetCustomAttribute<LuaSinceAttribute>()?.Version ?? "1.0.0", type);
    }

    private static LuaApiStruct ReadStruct(Type type, KnownTypes known)
    {
        var attribute = type.GetCustomAttribute<LuaStructAttribute>()!;
        var fields = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetCustomAttribute<LuaFieldAttribute>() is not null)
            .Select(p =>
            {
                var field = p.GetCustomAttribute<LuaFieldAttribute>()!;
                if (p.SetMethod is null)
                {
                    throw new InvalidOperationException($"Lua API: struct {attribute.Name}.{p.Name} needs a setter (init is enough)");
                }

                return new LuaApiStructField(p.Name, LuaTypeName(p.PropertyType, known, $"{attribute.Name}.{p.Name}", NullableOf(p)), field.Summary, field.Min, field.Max, p);
            })
            .ToList();
        return new LuaApiStruct(attribute.Name, attribute.Summary, fields, type);
    }

    private static LuaApiTable ReadTable(Type type, KnownTypes known)
    {
        var module = type.GetCustomAttribute<LuaModuleAttribute>();
        var luaType = type.GetCustomAttribute<LuaTypeAttribute>();
        var extends = type.GetCustomAttribute<LuaExtendsAttribute>();
        if ((module is null ? 0 : 1) + (luaType is null ? 0 : 1) + (extends is null ? 0 : 1) != 1)
        {
            throw new InvalidOperationException($"Lua API: {type.Name} needs exactly one of [LuaModule], [LuaType] or [LuaExtends]");
        }

        var kind = module is not null ? LuaApiTableKind.Module : luaType is not null ? LuaApiTableKind.Type : LuaApiTableKind.Extension;
        var name = module?.Name ?? luaType?.Name ?? extends!.TypeName;
        var implementation = module?.Implementation ?? luaType?.Implementation ?? LuaImplementation.Host;
        var since = type.GetCustomAttribute<LuaSinceAttribute>()?.Version ?? "1.0.0";
        var functions = new List<LuaApiFunction>();
        var flags = BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        foreach (var method in type.GetMethods(flags))
        {
            var function = method.GetCustomAttribute<LuaFunctionAttribute>();
            var luaEvent = method.GetCustomAttribute<LuaEventAttribute>();
            if (function is null && luaEvent is null)
            {
                continue;
            }

            functions.Add(ReadFunction(method, function, luaEvent, name, kind, implementation, since, known));
        }

        var properties = new List<LuaApiProperty>();
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            if (property.GetCustomAttribute<LuaPropertyAttribute>() is not { } attribute)
            {
                continue;
            }

            properties.Add(ReadProperty(property, attribute, name, implementation, since, known));
        }

        // Getter / setter pairs of extensions (static classes: no C# property can take self).
        var getters = type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttribute<LuaGetterAttribute>() is not null).ToList();
        foreach (var getter in getters)
        {
            var attribute = getter.GetCustomAttribute<LuaGetterAttribute>()!;
            if (getter.GetParameters().Length != 1 || getter.ReturnType == typeof(void))
            {
                throw new InvalidOperationException($"Lua API: getter {name}.{attribute.Name} must be static T Get(Self self)");
            }

            var setter = type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .FirstOrDefault(m => m.GetCustomAttribute<LuaSetterAttribute>()?.Name == attribute.Name);
            if (setter is not null && (setter.GetParameters().Length != 2 || setter.GetParameters()[1].ParameterType != getter.ReturnType))
            {
                throw new InvalidOperationException($"Lua API: setter {name}.{attribute.Name} must be static void Set(Self self, T value)");
            }

            properties.Add(new LuaApiProperty(name, attribute.Name, LuaTypeName(getter.ReturnType, known, $"{name}.{attribute.Name}",
                    new NullabilityInfoContext().Create(getter.ReturnParameter).ReadState == NullabilityState.Nullable),
                setter is null, attribute.Summary, attribute.Category, attribute.Min, attribute.Max, attribute.Tweenable, false,
                getter.GetCustomAttributes<LuaExampleAttribute>().Select(e => e.Code).ToList(), getter.GetCustomAttribute<LuaSinceAttribute>()?.Version ?? since,
                getter.GetCustomAttribute<LuaDeprecatedAttribute>()?.Replacement, implementation, null, getter, setter));
        }

        var duplicates = functions.Select(f => f.Name).Concat(properties.Select(p => p.Name)).GroupBy(n => n).FirstOrDefault(g => g.Count() > 1);
        if (duplicates is not null)
        {
            throw new InvalidOperationException($"Lua API: {name} has two members named {duplicates.Key}");
        }

        return new LuaApiTable(name, kind, module?.Summary ?? luaType?.Summary ?? string.Empty, module?.Extends ?? false, implementation,
            functions.OrderBy(f => f.Name, StringComparer.Ordinal).ToList(),
            properties.OrderBy(p => p.Name, StringComparer.Ordinal).ToList(),
            type.GetCustomAttributes<LuaExampleAttribute>().Select(e => e.Code).ToList(), since, type);
    }

    internal static LuaApiProperty ReadProperty(PropertyInfo property, LuaPropertyAttribute attribute, string owner, LuaImplementation implementation, string since, KnownTypes known)
    {
        var name = attribute.Name ?? property.Name;
        var readOnly = attribute.ReadOnly || property.SetMethod is not { IsPublic: true };
        return new LuaApiProperty(owner, name, attribute.Type ?? LuaTypeName(property.PropertyType, known, $"{owner}.{name}", NullableOf(property)), readOnly, attribute.Summary, attribute.Category,
            attribute.Min, attribute.Max, attribute.Tweenable, attribute.HideInInspector,
            property.GetCustomAttributes<LuaExampleAttribute>().Select(e => e.Code).ToList(),
            property.GetCustomAttribute<LuaSinceAttribute>()?.Version ?? since, property.GetCustomAttribute<LuaDeprecatedAttribute>()?.Replacement,
            attribute.ImplementedIn ?? implementation, property);
    }

    private static LuaApiFunction ReadFunction(MethodInfo method, LuaFunctionAttribute? function, LuaEventAttribute? luaEvent, string owner, LuaApiTableKind kind,
        LuaImplementation implementation, string since, KnownTypes known)
    {
        var name = function?.Name ?? method.Name;

        // The context is injected by the binder, never passed from Lua.
        var parameters = method.GetParameters().Where(p => p.ParameterType != typeof(LuaApiContext)).ToList();

        // Self: a type's (or an extended class's) instance method has it implicitly; an extension's static method takes it first.
        var isMethod = kind == LuaApiTableKind.Type && !method.IsStatic || kind == LuaApiTableKind.Extension;
        if (kind == LuaApiTableKind.Extension && method.IsStatic)
        {
            if (parameters.Count == 0)
            {
                throw new InvalidOperationException($"Lua API: extension {owner}.{name} must take the {owner} first");
            }

            parameters.RemoveAt(0);
        }

        var nullability = new NullabilityInfoContext();
        var luaParameters = parameters.Select(parameter =>
        {
            var info = parameter.GetCustomAttribute<LuaParamAttribute>();
            var nullable = nullability.Create(parameter).WriteState == NullabilityState.Nullable;
            var optional = parameter.HasDefaultValue || nullable;
            var defaultValue = parameter.HasDefaultValue ? parameter.DefaultValue : null;
            return new LuaApiParameter(parameter.Name!, info?.Type ?? LuaTypeName(parameter.ParameterType, known, $"{owner}.{name}({parameter.Name})", nullable), optional,
                parameter.HasDefaultValue ? DefaultText(defaultValue) : null, info?.Summary ?? string.Empty,
                info?.Min ?? double.NaN, info?.Max ?? double.NaN, info?.MaxLength ?? 0, info?.AllowNonFinite ?? false, parameter.ParameterType, defaultValue);
        }).ToList();

        // An optional parameter before a required one would make "left out" ambiguous.
        for (var i = 1; i < luaParameters.Count; i++)
        {
            if (luaParameters[i - 1].Optional && !luaParameters[i].Optional)
            {
                throw new InvalidOperationException($"Lua API: {owner}.{name}: optional {luaParameters[i - 1].Name} comes before required {luaParameters[i].Name}");
            }
        }

        var returnTypes = function?.ReturnTypes is { } declared
            ? declared.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList()
            : ReturnTypes(method, known, $"{owner}.{name}");
        if (luaEvent is not null && (returnTypes.Count != 1 || returnTypes[0] != "Connection"))
        {
            throw new InvalidOperationException($"Lua API: event {owner}.{name} must return a Connection");
        }

        return new LuaApiFunction(owner, name, isMethod, function?.Summary ?? string.Empty, function?.Returns ?? string.Empty, luaParameters, returnTypes,
            method.GetCustomAttributes<LuaExampleAttribute>().Select(e => e.Code).ToList(), method.GetCustomAttribute<LuaErrorsAttribute>()?.Text,
            method.GetCustomAttribute<LuaSinceAttribute>()?.Version ?? since, method.GetCustomAttribute<LuaDeprecatedAttribute>()?.Replacement,
            luaEvent?.Callback, function?.ImplementedIn ?? implementation, method);
    }

    private static List<string> ReturnTypes(MethodInfo method, KnownTypes known, string where)
    {
        var type = method.ReturnType;
        if (type == typeof(void))
        {
            return [];
        }

        if (type.IsGenericType && type.FullName!.StartsWith("System.ValueTuple`", StringComparison.Ordinal))
        {
            var names = method.ReturnParameter.GetCustomAttribute<TupleElementNamesAttribute>();
            var nullability = new NullabilityInfoContext().Create(method.ReturnParameter);
            return type.GetGenericArguments()
                .Select((t, i) => LuaTypeName(t, known, where, i < nullability.GenericTypeArguments.Length && nullability.GenericTypeArguments[i].ReadState == NullabilityState.Nullable))
                .ToList();
        }

        return [LuaTypeName(type, known, where, new NullabilityInfoContext().Create(method.ReturnParameter).ReadState == NullabilityState.Nullable)];
    }

    private static bool NullableOf(PropertyInfo property) =>
        new NullabilityInfoContext().Create(property).ReadState == NullabilityState.Nullable;

    private static string DefaultText(object? value) => value switch
    {
        null => "nil",
        bool b => b ? "true" : "false",
        string s => "\"" + s + "\"",
        Enum e => "\"" + e + "\"",
        IFormattable f => f.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "nil"
    };

    /// <summary>A C# type's name in Lua documentation; an unsupported type is an error (the binder could not convert it).</summary>
    internal static string LuaTypeName(Type type, KnownTypes known, string where, bool nullable = false)
    {
        var suffix = nullable ? "?" : string.Empty;
        if (Nullable.GetUnderlyingType(type) is { } underlying)
        {
            return LuaTypeName(underlying, known, where) + "?";
        }

        if (type == typeof(bool))
        {
            return "boolean" + suffix;
        }

        if (type == typeof(int) || type == typeof(long))
        {
            return "integer" + suffix;
        }

        if (type == typeof(float) || type == typeof(double))
        {
            return "number" + suffix;
        }

        if (type == typeof(string))
        {
            return "string" + suffix;
        }

        if (type == typeof(object))
        {
            return "any";
        }

        if (type == typeof(LuaVector2) || type == typeof(GuiVector2))
        {
            return "Vector2" + suffix;
        }

        if (type == typeof(Math.Vector3))
        {
            return "Vector3" + suffix;
        }

        if (type == typeof(LuaVector4))
        {
            return "Vector4" + suffix;
        }

        if (type == typeof(LuaQuaternion))
        {
            return "Quaternion" + suffix;
        }

        if (type == typeof(LuaMatrix4))
        {
            return "Matrix4" + suffix;
        }

        if (type == typeof(LuaColor) || type == typeof(GuiColor) || type == typeof(GuiRgba))
        {
            return "Color" + suffix;
        }

        if (type == typeof(GuiDim2))
        {
            return "Dim2" + suffix;
        }

        if (type == typeof(LuaCallback))
        {
            return "function" + suffix;
        }

        if (type == typeof(LuaNamedValues))
        {
            return "table" + suffix;
        }

        if (type == typeof(LuaConnection))
        {
            return "Connection" + suffix;
        }

        if (typeof(GuiElement).IsAssignableFrom(type))
        {
            return "GuiElement" + suffix;
        }

        if (typeof(IScriptObject).IsAssignableFrom(type))
        {
            return "ScriptObject" + suffix;
        }

        if (known.Enums.TryGetValue(type, out var enumName))
        {
            return enumName + suffix;
        }

        if (known.Structs.TryGetValue(type, out var structName))
        {
            return structName + suffix;
        }

        if (known.Handles.TryGetValue(type, out var handleName))
        {
            return handleName + suffix;
        }

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
        {
            return LuaTypeName(type.GetGenericArguments()[0], known, where) + "[]" + suffix;
        }

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IReadOnlyDictionary<,>) && type.GetGenericArguments()[0] == typeof(string))
        {
            return $"table<string, {LuaTypeName(type.GetGenericArguments()[1], known, where)}>" + suffix;
        }

        throw new InvalidOperationException($"Lua API: {where} uses {type.Name}, which the binder cannot convert (add a converter or use a supported type)");
    }
}
