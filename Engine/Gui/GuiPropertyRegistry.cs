using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Wisko.Engine.Scripting.Api;

namespace Wisko.Engine.Gui;

/// <summary>One extended element property: what it is, and how to read and write it.</summary>
public sealed class GuiPropertyInfo
{
    internal GuiPropertyInfo(PropertyInfo property, LuaPropertyAttribute attribute, int order)
    {
        Property = property;
        Name = attribute.Name ?? property.Name;
        Summary = attribute.Summary;
        Category = attribute.Category.Length > 0 ? attribute.Category : "Other";
        Min = attribute.Min;
        Max = attribute.Max;
        Tweenable = attribute.Tweenable;
        ReadOnly = attribute.ReadOnly || property.SetMethod is not { IsPublic: true };
        HideInInspector = attribute.HideInInspector;
        Order = order;
        // Typed delegates bound to the property's own accessors: no expression compiling (which cost about 0.3 ms per
        // accessor, 240 ms for the registry on first use), and as fast to call.
        var accessor = (Accessor)Activator.CreateInstance(typeof(Accessor<,>).MakeGenericType(property.DeclaringType!, property.PropertyType), property, !ReadOnly)!;
        Get = accessor.Get;
        if (!ReadOnly)
        {
            Set = accessor.Set;
        }
    }

    internal GuiPropertyInfo WithOrder(int order) => new(this, order);

    private GuiPropertyInfo(GuiPropertyInfo shared, int order)
    {
        Property = shared.Property;
        Name = shared.Name;
        Summary = shared.Summary;
        Category = shared.Category;
        Min = shared.Min;
        Max = shared.Max;
        Tweenable = shared.Tweenable;
        ReadOnly = shared.ReadOnly;
        HideInInspector = shared.HideInInspector;
        Order = order;
        Get = shared.Get;
        Set = shared.Set;
    }

    private abstract class Accessor
    {
        public abstract object? Get(GuiElement element);

        public abstract void Set(GuiElement element, object? value);
    }

    private sealed class Accessor<TOwner, TValue>(PropertyInfo property, bool writable) : Accessor
        where TOwner : GuiElement
    {
        private readonly Func<TOwner, TValue> _get = property.GetMethod!.CreateDelegate<Func<TOwner, TValue>>();
        private readonly Action<TOwner, TValue>? _set = writable ? property.SetMethod!.CreateDelegate<Action<TOwner, TValue>>() : null;

        public override object? Get(GuiElement element) => _get((TOwner)element);

        public override void Set(GuiElement element, object? value) => _set!((TOwner)element, (TValue)value!);
    }

    public string Name { get; }

    public string Summary { get; }

    public string Category { get; }

    public double Min { get; }

    public double Max { get; }

    public bool Tweenable { get; }

    public bool ReadOnly { get; }

    public bool HideInInspector { get; }

    /// <summary>The C# type of the value.</summary>
    public Type ValueType => Property.PropertyType;

    /// <summary>The class that declares it (GuiElement: every type has it).</summary>
    public Type Owner => Property.DeclaringType!;

    internal PropertyInfo Property { get; }

    /// <summary>The order it is applied in (values that depend on others, like a Slider's Value, come last).</summary>
    internal int Order { get; }

    public Func<GuiElement, object?> Get { get; }

    /// <summary>Null for a read-only property.</summary>
    public Action<GuiElement, object?>? Set { get; }
}

/// <summary>
/// The extended element properties (every [LuaProperty] of the GUI classes), per element type: the one list copying,
/// UI.json, tweens, Lua and the editor's inspector use. A property is written to UI.json only when it differs from the
/// type's default, so documents that use none of them save exactly as before.
/// </summary>
public static class GuiPropertyRegistry
{
    // Applied after the properties they depend on (ranges, option lists).
    private static readonly HashSet<string> Dependent = new(StringComparer.Ordinal) { "Value", "SelectedIndex", "CanvasPosition", "Checked" };

    private static readonly Dictionary<GuiElementType, IReadOnlyList<GuiPropertyInfo>> ByType = Build();
    private static readonly Dictionary<GuiElementType, GuiElement> Defaults =
        Enum.GetValues<GuiElementType>().ToDictionary(type => type, GuiElementFactory.Create);

    /// <summary>The element type's extended properties, in the order they are applied.</summary>
    public static IReadOnlyList<GuiPropertyInfo> For(GuiElementType type) => ByType[type];

    /// <summary>The element type's extended property of that name, or null.</summary>
    public static GuiPropertyInfo? Find(GuiElementType type, string name)
    {
        foreach (var property in ByType[type])
        {
            if (property.Name == name)
            {
                return property;
            }
        }

        return null;
    }

    /// <summary>A new element's value of the property.</summary>
    public static object? DefaultOf(GuiElementType type, GuiPropertyInfo property) => property.Get(Defaults[type]);

    /// <summary>Whether the element's value is its type's default.</summary>
    public static bool IsDefault(GuiElement element, GuiPropertyInfo property) => ValueEquals(property.Get(element), DefaultOf(element.Type, property));

    internal static void CopyExtended(GuiElement from, GuiElement to)
    {
        foreach (var property in ByType[from.Type])
        {
            if (property.Set is { } set)
            {
                set(to, property.Get(from));
            }
        }
    }

    /// <summary>Writes the element's extended properties that differ from its type's defaults.</summary>
    internal static void WriteExtended(Utf8JsonWriter writer, GuiElement element)
    {
        foreach (var property in ByType[element.Type])
        {
            if (property.Set is null || IsDefault(element, property))
            {
                continue;
            }

            writer.WritePropertyName(property.Name);
            WriteValue(writer, property.Get(element));
        }
    }

    /// <summary>
    /// Reads the element's extended properties present in <paramref name="item"/>: a value of the wrong kind is reported
    /// in <paramref name="repairs"/> and the default kept (as the original properties are). Absent ones keep their defaults.
    /// </summary>
    internal static void ReadExtended(JsonElement item, GuiElement element, string label, List<string> repairs)
    {
        foreach (var property in ByType[element.Type])
        {
            if (property.Set is not { } set || !item.TryGetProperty(property.Name, out var json))
            {
                continue;
            }

            if (TryRead(json, property.ValueType, out var value))
            {
                set(element, value);
            }
            else
            {
                repairs.Add($"'{label}': {property.Name} could not be read; the default was kept");
            }
        }
    }

    /// <summary>A value from JSON as the property's C# type (false when it is not one).</summary>
    public static bool TryRead(JsonElement json, Type type, out object? value)
    {
        value = null;
        try
        {
            if (type == typeof(bool))
            {
                if (json.ValueKind is JsonValueKind.True or JsonValueKind.False)
                {
                    value = json.GetBoolean();
                    return true;
                }

                return false;
            }

            if (type == typeof(int))
            {
                if (json.ValueKind == JsonValueKind.Number && json.TryGetDouble(out var number) && double.IsFinite(number))
                {
                    value = (int)global::System.Math.Clamp(global::System.Math.Round(number), int.MinValue, int.MaxValue);
                    return true;
                }

                return false;
            }

            if (type == typeof(float) || type == typeof(double))
            {
                if (json.ValueKind == JsonValueKind.Number && json.TryGetDouble(out var number) && double.IsFinite(number))
                {
                    value = type == typeof(float) ? (object)(float)number : number;
                    return true;
                }

                return false;
            }

            if (type == typeof(string))
            {
                if (json.ValueKind == JsonValueKind.String)
                {
                    value = json.GetString();
                    return true;
                }

                return false;
            }

            if (type.IsEnum)
            {
                if (json.ValueKind == JsonValueKind.String && Enum.TryParse(type, json.GetString(), ignoreCase: false, out var parsed) && Enum.IsDefined(type, parsed!)
                    && parsed!.ToString() == json.GetString())
                {
                    value = parsed;
                    return true;
                }

                return false;
            }

            if (type == typeof(GuiRgba))
            {
                if (Numbers(json, 4) is { } c && c.All(v => v is >= 0 and <= 255))
                {
                    value = new GuiRgba((byte)c[0], (byte)c[1], (byte)c[2], (byte)c[3]);
                    return true;
                }

                return false;
            }

            if (type == typeof(GuiVector2))
            {
                if (Numbers(json, 2) is { } v)
                {
                    value = new GuiVector2((float)v[0], (float)v[1]);
                    return true;
                }

                return false;
            }

            if (type == typeof(GuiDim2))
            {
                if (Numbers(json, 4) is { } d)
                {
                    value = new GuiDim2((float)d[0], (float)d[1], (float)d[2], (float)d[3]);
                    return true;
                }

                return false;
            }

            if (type == typeof(IReadOnlyList<string>))
            {
                if (json.ValueKind == JsonValueKind.Array && json.EnumerateArray().All(e => e.ValueKind == JsonValueKind.String))
                {
                    value = json.EnumerateArray().Select(e => e.GetString()!).ToArray();
                    return true;
                }

                return false;
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException)
        {
            return false;
        }

        return false;
    }

    /// <summary>Two property values compare equal (lists by their items).</summary>
    public static bool ValueEquals(object? a, object? b) =>
        a is IReadOnlyList<string> listA && b is IReadOnlyList<string> listB ? listA.SequenceEqual(listB) : Equals(a, b);

    private static void WriteValue(Utf8JsonWriter writer, object? value)
    {
        switch (value)
        {
            case bool flag:
                writer.WriteBooleanValue(flag);
                break;
            case int number:
                writer.WriteNumberValue(number);
                break;
            case float number:
                writer.WriteNumberValue(number);
                break;
            case double number:
                writer.WriteNumberValue(number);
                break;
            case string text:
                writer.WriteStringValue(text);
                break;
            case Enum named:
                writer.WriteStringValue(named.ToString());
                break;
            case GuiRgba color:
                writer.WriteStartArray();
                writer.WriteNumberValue(color.R);
                writer.WriteNumberValue(color.G);
                writer.WriteNumberValue(color.B);
                writer.WriteNumberValue(color.A);
                writer.WriteEndArray();
                break;
            case GuiVector2 vector:
                writer.WriteStartArray();
                writer.WriteNumberValue(vector.X);
                writer.WriteNumberValue(vector.Y);
                writer.WriteEndArray();
                break;
            case GuiDim2 dim:
                writer.WriteStartArray();
                writer.WriteNumberValue(dim.X.Scale);
                writer.WriteNumberValue(dim.X.Offset);
                writer.WriteNumberValue(dim.Y.Scale);
                writer.WriteNumberValue(dim.Y.Offset);
                writer.WriteEndArray();
                break;
            case IReadOnlyList<string> list:
                writer.WriteStartArray();
                foreach (var item in list)
                {
                    writer.WriteStringValue(item);
                }

                writer.WriteEndArray();
                break;
            default:
                writer.WriteNullValue();
                break;
        }
    }

    private static double[]? Numbers(JsonElement json, int count)
    {
        if (json.ValueKind != JsonValueKind.Array || json.GetArrayLength() != count)
        {
            return null;
        }

        var values = new double[count];
        var i = 0;
        foreach (var item in json.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Number || !item.TryGetDouble(out var number) || !double.IsFinite(number) || global::System.Math.Abs(number) > float.MaxValue)
            {
                return null;
            }

            values[i++] = number;
        }

        return values;
    }

    private static Dictionary<GuiElementType, IReadOnlyList<GuiPropertyInfo>> Build()
    {
        var result = new Dictionary<GuiElementType, IReadOnlyList<GuiPropertyInfo>>();
        // One accessor per property, shared by every element type that has it (GuiElement's own: all ten).
        var shared = new Dictionary<PropertyInfo, GuiPropertyInfo>();
        foreach (var type in Enum.GetValues<GuiElementType>())
        {
            var list = new List<GuiPropertyInfo>();
            var order = 0;
            // GuiElement's own first, then the concrete type's (each class's declared properties in declaration order).
            var chain = new List<Type>();
            for (var current = GuiElementFactory.ClrTypeOf(type); current is not null && typeof(GuiElement).IsAssignableFrom(current); current = current.BaseType)
            {
                chain.Insert(0, current);
            }

            foreach (var clr in chain)
            {
                foreach (var property in clr.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).OrderBy(p => p.MetadataToken))
                {
                    if (property.GetCustomAttribute<LuaPropertyAttribute>() is { ImplementedIn: not LuaImplementation.Lua } attribute)
                    {
                        var position = Dependent.Contains(property.Name) ? 1000 + order++ : order++;
                        if (!shared.TryGetValue(property, out var info))
                        {
                            shared[property] = info = new GuiPropertyInfo(property, attribute, position);
                        }

                        list.Add(info.Order == position ? info : info.WithOrder(position));
                    }
                }
            }

            result[type] = list.OrderBy(p => p.Order).ToList();
        }

        return result;
    }

    /// <summary>A value as the inspector shows it.</summary>
    public static string Format(object? value) => value switch
    {
        null => string.Empty,
        bool flag => flag ? "true" : "false",
        float number => number.ToString("0.###", CultureInfo.InvariantCulture),
        double number => number.ToString("0.####", CultureInfo.InvariantCulture),
        int number => number.ToString(CultureInfo.InvariantCulture),
        GuiRgba color => color.A == 255 ? $"#{color.R:X2}{color.G:X2}{color.B:X2}" : $"#{color.R:X2}{color.G:X2}{color.B:X2}{color.A:X2}",
        GuiVector2 vector => FormattableString.Invariant($"{vector.X:0.###}, {vector.Y:0.###}"),
        GuiDim2 dim => FormattableString.Invariant($"{dim.X.Scale:0.###}, {dim.X.Offset:0.###}, {dim.Y.Scale:0.###}, {dim.Y.Offset:0.###}"),
        IReadOnlyList<string> list => string.Join(", ", list),
        _ => value.ToString() ?? string.Empty
    };

    /// <summary>A value typed in the inspector as the property's type (null when it is not one).</summary>
    public static bool TryParse(string text, Type type, out object? value)
    {
        value = null;
        text = text.Trim();
        var invariant = CultureInfo.InvariantCulture;
        if (type == typeof(bool))
        {
            if (text is "true" or "false")
            {
                value = text == "true";
                return true;
            }

            return false;
        }

        if (type == typeof(int))
        {
            if (double.TryParse(text, NumberStyles.Float, invariant, out var number) && double.IsFinite(number))
            {
                value = (int)global::System.Math.Clamp(global::System.Math.Round(number), int.MinValue, int.MaxValue);
                return true;
            }

            return false;
        }

        if (type == typeof(float) || type == typeof(double))
        {
            if (double.TryParse(text, NumberStyles.Float, invariant, out var number) && double.IsFinite(number))
            {
                value = type == typeof(float) ? (object)(float)number : number;
                return true;
            }

            return false;
        }

        if (type == typeof(string))
        {
            value = text;
            return true;
        }

        if (type.IsEnum)
        {
            var match = Enum.GetNames(type).FirstOrDefault(name => name.Equals(text, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                value = Enum.Parse(type, match);
                return true;
            }

            return false;
        }

        if (type == typeof(GuiRgba))
        {
            var hex = text.TrimStart('#');
            if (hex.Length is 6 or 8 && uint.TryParse(hex, NumberStyles.HexNumber, invariant, out var bits))
            {
                value = hex.Length == 6
                    ? new GuiRgba((byte)(bits >> 16), (byte)(bits >> 8), (byte)bits)
                    : new GuiRgba((byte)(bits >> 24), (byte)(bits >> 16), (byte)(bits >> 8), (byte)bits);
                return true;
            }

            return false;
        }

        var parts = text.Split(',', StringSplitOptions.TrimEntries);
        if (type == typeof(GuiVector2) && parts.Length == 2 && TryFloats(parts, out var v))
        {
            value = new GuiVector2(v[0], v[1]);
            return true;
        }

        if (type == typeof(GuiDim2) && parts.Length == 4 && TryFloats(parts, out var d))
        {
            value = new GuiDim2(d[0], d[1], d[2], d[3]);
            return true;
        }

        if (type == typeof(IReadOnlyList<string>))
        {
            value = text.Length == 0 ? Array.Empty<string>() : parts;
            return true;
        }

        return false;
    }

    private static bool TryFloats(string[] parts, out float[] values)
    {
        values = new float[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]) || !float.IsFinite(values[i]))
            {
                return false;
            }
        }

        return true;
    }
}
