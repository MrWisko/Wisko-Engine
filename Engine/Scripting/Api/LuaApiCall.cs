using System.Globalization;
using System.Text;
using KeraLua;
using Wisko.Engine.Gui;
using LuaState = KeraLua.Lua;
using WVector3 = Wisko.Engine.Math.Vector3;

namespace Wisko.Engine.Scripting.Api;

/// <summary>A wrong argument: the binder reports it as "Owner.Function: message" at the script's line.</summary>
internal sealed class LuaApiArgumentException(string message) : Exception(message);

/// <summary>
/// One call from Lua into a bound C# member: typed reads of its arguments and typed pushes of its results, used by the
/// invokers <see cref="LuaApiBinder"/> compiles (one per member, on its first call). Arguments are checked exactly
/// (a number is a number, not a numeric string; a vector is a table with numeric fields; an enum is one of its names),
/// never by calling Lua metamethods: nothing here can raise a Lua error, so no longjmp ever crosses managed frames.
/// </summary>
public sealed class LuaApiCall
{
    /// <summary>The most entries a list argument or result may have.</summary>
    public const int MaxListLength = 100_000;

    internal LuaApiCall(LuaApiBinder binder)
    {
        Binder = binder;
    }

    internal LuaApiBinder Binder { get; }

    internal LuaState Lua { get; private set; } = null!;

    /// <summary>The engine services of the runtime making the call.</summary>
    public LuaApiContext Context => Binder.Context;

    internal void Begin(LuaState lua) => Lua = lua;

    // ---------------------------------------------------------------------------------------------------------------
    // Arguments

    /// <summary>Whether the argument was left out (nothing at that position, or nil).</summary>
    public bool IsNone(int index) => Lua.Type(index) is LuaType.None or LuaType.Nil;

    public double Number(int index, LuaApiParameter parameter)
    {
        if (Lua.Type(index) != LuaType.Number)
        {
            throw Wrong(index, parameter, "a number");
        }

        var value = Lua.ToNumber(index);
        if (!parameter.AllowNonFinite && !double.IsFinite(value))
        {
            throw new LuaApiArgumentException($"{parameter.Name} must be a finite number, got {Text(value)}");
        }

        CheckRange(value, parameter);
        return value;
    }

    public float Single(int index, LuaApiParameter parameter)
    {
        var value = Number(index, parameter);
        if (double.IsFinite(value) && global::System.Math.Abs(value) > float.MaxValue)
        {
            throw new LuaApiArgumentException($"{parameter.Name} is too large ({Text(value)})");
        }

        return (float)value;
    }

    public long Int64(int index, LuaApiParameter parameter)
    {
        if (Lua.Type(index) != LuaType.Number)
        {
            throw Wrong(index, parameter, "a whole number");
        }

        if (Lua.IsInteger(index))
        {
            var integer = Lua.ToInteger(index);
            CheckRange(integer, parameter);
            return integer;
        }

        var value = Lua.ToNumber(index);
        if (!double.IsFinite(value) || value != global::System.Math.Floor(value) || value < long.MinValue || value >= 9.2233720368547758e18)
        {
            throw new LuaApiArgumentException($"{parameter.Name} must be a whole number, got {Text(value)}");
        }

        CheckRange(value, parameter);
        return (long)value;
    }

    public int Int32(int index, LuaApiParameter parameter)
    {
        var value = Int64(index, parameter);
        if (value is < int.MinValue or > int.MaxValue)
        {
            throw new LuaApiArgumentException($"{parameter.Name} is out of range ({value})");
        }

        return (int)value;
    }

    public bool Boolean(int index, LuaApiParameter parameter)
    {
        if (Lua.Type(index) != LuaType.Boolean)
        {
            throw Wrong(index, parameter, "true or false");
        }

        return Lua.ToBoolean(index);
    }

    /// <summary>A string; a number is accepted and written as Lua writes it (5, 2.5).</summary>
    public string String(int index, LuaApiParameter parameter)
    {
        string text;
        switch (Lua.Type(index))
        {
            case LuaType.String:
                text = Lua.ToString(index, false) ?? string.Empty;
                break;
            case LuaType.Number:
                text = Lua.IsInteger(index) ? Lua.ToInteger(index).ToString(CultureInfo.InvariantCulture) : Text(Lua.ToNumber(index));
                break;
            default:
                throw Wrong(index, parameter, "a string");
        }

        if (parameter.MaxLength > 0 && Encoding.UTF8.GetByteCount(text) > parameter.MaxLength)
        {
            throw new LuaApiArgumentException($"{parameter.Name} is longer than {parameter.MaxLength} bytes");
        }

        return text;
    }

    public T Enum<T>(int index, LuaApiParameter parameter)
        where T : struct, Enum
    {
        if (Lua.Type(index) != LuaType.String)
        {
            throw Wrong(index, parameter, $"one of {EnumNames<T>.List}");
        }

        var name = Lua.ToString(index, false) ?? string.Empty;
        if (!EnumNames<T>.ByName.TryGetValue(name, out var value))
        {
            throw new LuaApiArgumentException($"{parameter.Name} must be one of {EnumNames<T>.List}, got \"{Truncate(name)}\"");
        }

        return value;
    }

    public LuaVector2 Vector2(int index, LuaApiParameter parameter)
    {
        var (x, y, _, _) = Fields(index, parameter, "a Vector2", "x", "y", null, null);
        return new LuaVector2(x, y);
    }

    public WVector3 Vector3(int index, LuaApiParameter parameter)
    {
        var (x, y, z, _) = Fields(index, parameter, "a Vector3", "x", "y", "z", null);
        if (global::System.Math.Abs(x) > float.MaxValue || global::System.Math.Abs(y) > float.MaxValue || global::System.Math.Abs(z) > float.MaxValue)
        {
            throw new LuaApiArgumentException($"{parameter.Name} is too large");
        }

        return new WVector3((float)x, (float)y, (float)z);
    }

    public LuaVector4 Vector4(int index, LuaApiParameter parameter)
    {
        var (x, y, z, w) = Fields(index, parameter, "a Vector4", "x", "y", "z", "w");
        return new LuaVector4(x, y, z, w);
    }

    public LuaQuaternion Quaternion(int index, LuaApiParameter parameter)
    {
        var (x, y, z, w) = Fields(index, parameter, "a Quaternion", "x", "y", "z", "w");
        return new LuaQuaternion(x, y, z, w);
    }

    /// <summary>A Color (r, g, b and optional a, each 0 to 1) or a "#RRGGBB" / "#RRGGBBAA" / "#RGB" string.</summary>
    public LuaColor Color(int index, LuaApiParameter parameter)
    {
        if (Lua.Type(index) == LuaType.String)
        {
            var text = Lua.ToString(index, false);
            if (LuaColor.TryParseHex(text, out var parsed))
            {
                return parsed;
            }

            throw new LuaApiArgumentException($"{parameter.Name} must be a Color or \"#RRGGBB\", got \"{Truncate(text ?? string.Empty)}\"");
        }

        if (Lua.Type(index) != LuaType.Table)
        {
            throw Wrong(index, parameter, "a Color (or \"#RRGGBB\")");
        }

        var r = Field(index, "r");
        var g = Field(index, "g");
        var b = Field(index, "b");
        var a = Field(index, "a") ?? 1d;
        if (r is not { } red || g is not { } green || b is not { } blue)
        {
            throw new LuaApiArgumentException($"{parameter.Name} must be a Color (numbers r, g, b from 0 to 1)");
        }

        if (!double.IsFinite(red) || !double.IsFinite(green) || !double.IsFinite(blue) || !double.IsFinite(a))
        {
            throw new LuaApiArgumentException($"{parameter.Name} must have finite r, g, b and a");
        }

        return new LuaColor(red, green, blue, a);
    }

    public GuiColor GuiColor(int index, LuaApiParameter parameter)
    {
        var color = Color(index, parameter);
        return new GuiColor(LuaColor.ToByte(color.R), LuaColor.ToByte(color.G), LuaColor.ToByte(color.B));
    }

    /// <summary>A GUI colour with transparency: a Color (or hex string), alpha from a (default 1).</summary>
    public GuiRgba GuiRgba(int index, LuaApiParameter parameter)
    {
        var color = Color(index, parameter);
        return new GuiRgba(LuaColor.ToByte(color.R), LuaColor.ToByte(color.G), LuaColor.ToByte(color.B), LuaColor.ToByte(color.A));
    }

    /// <summary>A GUI pixel pair: a Vector2 (x, y); not finite or beyond float range is refused.</summary>
    public GuiVector2 GuiVector2(int index, LuaApiParameter parameter)
    {
        var (x, y, _, _) = Fields(index, parameter, "a Vector2", "x", "y", null, null);
        if (global::System.Math.Abs(x) > float.MaxValue || global::System.Math.Abs(y) > float.MaxValue)
        {
            throw new LuaApiArgumentException($"{parameter.Name} is too large");
        }

        if (!double.IsNaN(parameter.Min) && (x < parameter.Min || y < parameter.Min))
        {
            throw new LuaApiArgumentException($"{parameter.Name} must be at least {parameter.Min.ToString(global::System.Globalization.CultureInfo.InvariantCulture)} on both axes");
        }

        return new GuiVector2((float)x, (float)y);
    }

    /// <summary>A Dim2 (xScale, xOffset, yScale, yOffset).</summary>
    public GuiDim2 Dim2(int index, LuaApiParameter parameter)
    {
        if (Lua.Type(index) != LuaType.Table)
        {
            throw Wrong(index, parameter, "a Dim2");
        }

        // Dim2.new(...) or, as the GUI's Position / Size options take it, { xScale, xOffset, yScale, yOffset }.
        var xs = Field(index, "xScale") ?? Item(index, 1);
        var xo = Field(index, "xOffset") ?? Item(index, 2);
        var ys = Field(index, "yScale") ?? Item(index, 3);
        var yo = Field(index, "yOffset") ?? Item(index, 4);
        if (xs is not { } a || xo is not { } b || ys is not { } c || yo is not { } d)
        {
            throw new LuaApiArgumentException($"{parameter.Name} must be a Dim2 (Dim2.new(xScale, xOffset, yScale, yOffset), or {{ xScale, xOffset, yScale, yOffset }})");
        }

        if (!double.IsFinite(a) || !double.IsFinite(b) || !double.IsFinite(c) || !double.IsFinite(d)
            || global::System.Math.Abs(a) > float.MaxValue || global::System.Math.Abs(b) > float.MaxValue
            || global::System.Math.Abs(c) > float.MaxValue || global::System.Math.Abs(d) > float.MaxValue)
        {
            throw new LuaApiArgumentException($"{parameter.Name} must have finite numbers");
        }

        return new GuiDim2((float)a, (float)b, (float)c, (float)d);
    }

    /// <summary>A function the host keeps (owned by the running script; let go when that script stops).</summary>
    public LuaCallback Callback(int index, LuaApiParameter parameter)
    {
        if (Lua.Type(index) != LuaType.Function)
        {
            throw Wrong(index, parameter, "a function");
        }

        return Binder.Context.Keep(Lua, index) ?? throw new LuaApiArgumentException("functions can only be given while a script runs");
    }

    /// <summary>A handle of a [LuaType] class.</summary>
    public T Handle<T>(int index, LuaApiParameter? parameter)
        where T : class
    {
        var name = parameter?.Name ?? "self";
        if (Lua.Type(index) != LuaType.UserData)
        {
            throw new LuaApiArgumentException(parameter is null
                ? $"call it with a colon on a {Binder.HandleTypeName(typeof(T))}"
                : $"{name} must be a {Binder.HandleTypeName(typeof(T))}, got a {TypeName(index)}");
        }

        var found = Binder.ReadHandle(Lua, index, typeof(T), out var problem);
        return found as T ?? throw new LuaApiArgumentException(problem ?? $"{name} must be a {Binder.HandleTypeName(typeof(T))}");
    }

    /// <summary>A GUI element given as an argument (a script's element wrapper).</summary>
    public T Element<T>(int index, LuaApiParameter parameter)
        where T : GuiElement
    {
        var id = Binder.ElementIdOf(Lua, index);
        if (id is not { } elementId)
        {
            throw Wrong(index, parameter, "a GUI element");
        }

        return ElementById<T>(elementId, parameter.Name);
    }

    /// <summary>The GUI element a GuiElement member was called on (its wrapper passes the element's Id).</summary>
    public T SelfElement<T>(int index)
        where T : GuiElement => Lua.Type(index) == LuaType.Number && Lua.IsInteger(index)
        ? ElementById<T>(Lua.ToInteger(index), "self")
        : throw new LuaApiArgumentException("call it with a colon on a GUI element");

    private T ElementById<T>(long id, string name)
        where T : GuiElement
    {
        var element = Binder.Context.ResolveElement(id) ?? throw new LuaApiArgumentException($"GUI element #{id} no longer exists");
        return element as T ?? throw new LuaApiArgumentException($"{name}: a {element.Type} cannot do this (it needs a {GuiTypeName(typeof(T))})");
    }

    /// <summary>A scene object given as an argument (a script's object wrapper).</summary>
    public IScriptObject ScriptObject(int index, LuaApiParameter parameter)
    {
        var id = Binder.ObjectIdOf(Lua, index);
        if (id is not { } objectId)
        {
            throw Wrong(index, parameter, "a scene object");
        }

        return Binder.Context.ResolveObject(objectId) ?? throw new LuaApiArgumentException($"{parameter.Name}: that object no longer exists");
    }

    /// <summary>The scene object a ScriptObject member was called on (its wrapper passes the object's Id).</summary>
    public IScriptObject SelfObject(int index) => Lua.Type(index) == LuaType.Number && Lua.IsInteger(index)
        ? Binder.Context.ResolveObject(Lua.ToInteger(index)) ?? throw new LuaApiArgumentException("that object no longer exists")
        : throw new LuaApiArgumentException("call it with a colon on a scene object");

    /// <summary>nil, a boolean, a number or a string (tables and functions are refused).</summary>
    public object? Any(int index, LuaApiParameter parameter) => Lua.Type(index) switch
    {
        LuaType.None or LuaType.Nil => null,
        LuaType.Boolean => Lua.ToBoolean(index),
        LuaType.Number => Lua.IsInteger(index) ? Lua.ToInteger(index) : Lua.ToNumber(index),
        LuaType.String => Lua.ToString(index, false),
        _ => throw Wrong(index, parameter, "nil, a boolean, a number or a string")
    };

    /// <summary>A list (a table with entries 1..n), each entry read by <paramref name="read"/> at the top of the stack.</summary>
    public IReadOnlyList<T> List<T>(int index, LuaApiParameter parameter, Func<LuaApiCall, int, LuaApiParameter, T> read)
    {
        if (Lua.Type(index) != LuaType.Table)
        {
            throw Wrong(index, parameter, "a list (a table)");
        }

        var absolute = Lua.AbsIndex(index);
        var length = Lua.RawLen(absolute);
        if (length > MaxListLength)
        {
            throw new LuaApiArgumentException($"{parameter.Name} has more than {MaxListLength:N0} entries");
        }

        var result = new List<T>(length);
        var entry = parameter with { Name = parameter.Name + "[]" };
        for (var i = 1; i <= length; i++)
        {
            Lua.RawGetInteger(absolute, i);
            try
            {
                result.Add(read(this, Lua.GetTop(), entry with { Name = $"{parameter.Name}[{i}]" }));
            }
            finally
            {
                Lua.Pop(1);
            }
        }

        return result;
    }

    /// <summary>A table of named values (string keys), read while the call runs (Tween goals): see <see cref="LuaNamedValues"/>.</summary>
    public LuaNamedValues Table(int index, LuaApiParameter parameter)
    {
        if (Lua.Type(index) != LuaType.Table)
        {
            throw Wrong(index, parameter, "a table");
        }

        var absolute = Lua.AbsIndex(index);
        var keys = new List<string>();
        Lua.PushNil();
        while (Lua.Next(absolute))
        {
            if (Lua.Type(-2) != LuaType.String)
            {
                Lua.Pop(2);
                throw new LuaApiArgumentException($"{parameter.Name} must have only names as keys");
            }

            keys.Add(Lua.ToString(-2, false) ?? string.Empty);
            Lua.Pop(1);
            if (keys.Count > 256)
            {
                Lua.Pop(1);
                throw new LuaApiArgumentException($"{parameter.Name} has more than 256 entries");
            }
        }

        keys.Sort(StringComparer.Ordinal);
        return new LuaNamedValues(this, absolute, parameter.Name, keys);
    }

    /// <summary>The value at the index as the given C# type (the GUI value types, numbers, booleans, strings, enums).</summary>
    internal object ReadAs(Type type, int index, LuaApiParameter parameter)
    {
        if (type == typeof(double))
        {
            return Number(index, parameter);
        }

        if (type == typeof(float))
        {
            return Single(index, parameter);
        }

        if (type == typeof(int))
        {
            return Int32(index, parameter);
        }

        if (type == typeof(bool))
        {
            return Boolean(index, parameter);
        }

        if (type == typeof(string))
        {
            return String(index, parameter);
        }

        if (type == typeof(GuiRgba))
        {
            return GuiRgba(index, parameter);
        }

        if (type == typeof(GuiColor))
        {
            return GuiColor(index, parameter);
        }

        if (type == typeof(GuiVector2))
        {
            return GuiVector2(index, parameter);
        }

        if (type == typeof(GuiDim2))
        {
            return Dim2(index, parameter);
        }

        if (type.IsEnum)
        {
            return typeof(LuaApiCall).GetMethod(nameof(Enum))!.MakeGenericMethod(type).Invoke(this, [index, parameter])!;
        }

        throw new LuaApiArgumentException($"{parameter.Name}: values of this kind cannot be given here");
    }

    /// <summary>A [LuaStruct] table: its listed fields only (an unknown field is an error, so a typo is not ignored).</summary>
    public T Struct<T>(int index, LuaApiParameter parameter)
        where T : new()
    {
        if (Lua.Type(index) != LuaType.Table)
        {
            throw Wrong(index, parameter, $"a {Binder.StructName(typeof(T))} table");
        }

        return (T)Binder.ReadStruct(this, Lua.AbsIndex(index), typeof(T), parameter.Name);
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Results

    public void Push(double value) => Lua.PushNumber(value);

    public void Push(float value) => Lua.PushNumber(value);

    public void Push(int value) => Lua.PushInteger(value);

    public void Push(long value) => Lua.PushInteger(value);

    public void Push(bool value) => Lua.PushBoolean(value);

    public void Push(string? value)
    {
        if (value is null)
        {
            Lua.PushNil();
        }
        else
        {
            Lua.PushString(value);
        }
    }

    public void PushEnum<T>(T value)
        where T : struct, Enum => Lua.PushString(EnumNames<T>.NameOf(value));

    public void Push(LuaVector2 value) => PushValue(Binder.Vector2Metatable, "x", value.X, "y", value.Y);

    public void Push(WVector3 value) => PushValue(Binder.Vector3Metatable, "x", value.X, "y", value.Y, "z", value.Z);

    public void Push(LuaVector4 value) => PushValue(Binder.Vector4Metatable, "x", value.X, "y", value.Y, "z", value.Z, "w", value.W);

    public void Push(LuaQuaternion value) => PushValue(Binder.QuaternionMetatable, "x", value.X, "y", value.Y, "z", value.Z, "w", value.W);

    public void Push(LuaColor value) => PushValue(Binder.ColorMetatable, "r", value.R, "g", value.G, "b", value.B, "a", value.A);

    public void Push(GuiColor value) => Push(LuaColor.FromBytes(value.R, value.G, value.B));

    public void Push(GuiRgba value) => Push(LuaColor.FromBytes(value.R, value.G, value.B, value.A));

    public void Push(GuiVector2 value) => PushValue(Binder.Vector2Metatable, "x", value.X, "y", value.Y);

    public void Push(GuiDim2 value) =>
        PushValue(Binder.Dim2Metatable, "xScale", value.X.Scale, "xOffset", value.X.Offset, "yScale", value.Y.Scale, "yOffset", value.Y.Offset);

    /// <summary>A [LuaType] object as its handle (the same handle every time for the same object); nil for null.</summary>
    public void PushHandle(object? value)
    {
        if (value is null)
        {
            Lua.PushNil();
            return;
        }

        Binder.PushHandle(Lua, value);
    }

    /// <summary>A GUI element: its Id, which the Lua side turns into the calling script's own wrapper.</summary>
    public void PushElement(GuiElement? element)
    {
        if (element is null || element.Document is null)
        {
            Lua.PushNil();
        }
        else
        {
            Lua.PushInteger(element.Id);
        }
    }

    /// <summary>A scene object: its Id, which the Lua side turns into the calling script's own wrapper.</summary>
    public void PushObject(IScriptObject? target)
    {
        var id = target is null ? 0 : Binder.Context.IdOfObject(target);
        if (id == 0)
        {
            Lua.PushNil();
        }
        else
        {
            Lua.PushInteger(id);
        }
    }

    /// <summary>A connection: its Id, which the Lua side turns into a Connection.</summary>
    public void PushConnection(LuaConnection? connection)
    {
        if (connection is null)
        {
            Lua.PushNil();
        }
        else
        {
            Lua.PushInteger(connection.Id);
        }
    }

    public void PushAny(object? value)
    {
        switch (value)
        {
            case null:
                Lua.PushNil();
                break;
            case bool b:
                Lua.PushBoolean(b);
                break;
            case int i:
                Lua.PushInteger(i);
                break;
            case long l:
                Lua.PushInteger(l);
                break;
            case float f:
                Lua.PushNumber(f);
                break;
            case double d:
                Lua.PushNumber(d);
                break;
            case string s:
                Lua.PushString(s);
                break;
            case LuaVector2 v2:
                Push(v2);
                break;
            case WVector3 v3:
                Push(v3);
                break;
            case LuaColor color:
                Push(color);
                break;
            default:
                Lua.PushString(value.ToString() ?? string.Empty);
                break;
        }
    }

    public void PushList<T>(IReadOnlyList<T>? values, Action<LuaApiCall, T> push)
    {
        if (values is null)
        {
            Lua.PushNil();
            return;
        }

        var count = global::System.Math.Min(values.Count, MaxListLength);
        Lua.CreateTable(count, 0);
        for (var i = 0; i < count; i++)
        {
            if (!Lua.CheckStack(4))
            {
                throw new InvalidOperationException("Lua stack exhausted");
            }

            push(this, values[i]);
            Lua.RawSetInteger(-2, i + 1);
        }
    }

    public void PushStruct<T>(T value) => Binder.PushStruct(this, value, typeof(T));

    // ---------------------------------------------------------------------------------------------------------------
    // Helpers

    private void PushValue(int metatable, string k1, double v1, string k2, double v2, string? k3 = null, double v3 = 0, string? k4 = null, double v4 = 0)
    {
        Lua.CreateTable(0, k4 is not null ? 4 : k3 is not null ? 3 : 2);
        Lua.PushNumber(v1);
        Lua.SetField(-2, k1);
        Lua.PushNumber(v2);
        Lua.SetField(-2, k2);
        if (k3 is not null)
        {
            Lua.PushNumber(v3);
            Lua.SetField(-2, k3);
        }

        if (k4 is not null)
        {
            Lua.PushNumber(v4);
            Lua.SetField(-2, k4);
        }

        if (metatable != LuaScriptInstance.NoReference)
        {
            Lua.RawGetInteger(LuaRegistry.Index, metatable);
            Lua.SetMetaTable(-2);
        }
    }

    // A table's numeric fields read raw (never through metamethods).
    private (double X, double Y, double Z, double W) Fields(int index, LuaApiParameter parameter, string what, string k1, string k2, string? k3, string? k4)
    {
        if (Lua.Type(index) != LuaType.Table)
        {
            throw Wrong(index, parameter, what);
        }

        var a = Field(index, k1);
        var b = Field(index, k2);
        var c = k3 is null ? 0d : Field(index, k3);
        var d = k4 is null ? 0d : Field(index, k4);
        if (a is not { } x || b is not { } y || c is not { } z || d is not { } w)
        {
            var names = string.Join(", ", new[] { k1, k2, k3, k4 }.Where(k => k is not null));
            throw new LuaApiArgumentException($"{parameter.Name} must be {what} (numbers {names})");
        }

        if (!parameter.AllowNonFinite && (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(z) || !double.IsFinite(w)))
        {
            throw new LuaApiArgumentException($"{parameter.Name} must have finite numbers");
        }

        return (x, y, z, w);
    }

    private double? Item(int index, int position)
    {
        var type = Lua.RawGetInteger(index, position);
        try
        {
            return type == LuaType.Number ? Lua.ToNumber(-1) : null;
        }
        finally
        {
            Lua.Pop(1);
        }
    }

    private double? Field(int index, string key)
    {
        var absolute = Lua.AbsIndex(index);
        Lua.PushString(key);
        var type = Lua.RawGet(absolute);
        try
        {
            return type == LuaType.Number ? Lua.ToNumber(-1) : null;
        }
        finally
        {
            Lua.Pop(1);
        }
    }

    private static void CheckRange(double value, LuaApiParameter parameter)
    {
        if (!double.IsNaN(parameter.Min) && value < parameter.Min || !double.IsNaN(parameter.Max) && value > parameter.Max)
        {
            throw new LuaApiArgumentException($"{parameter.Name} must be {RangeText(parameter.Min, parameter.Max)}, got {Text(value)}");
        }
    }

    internal static string RangeText(double min, double max) =>
        double.IsNaN(min) ? $"at most {Text(max)}" : double.IsNaN(max) ? $"at least {Text(min)}" : $"from {Text(min)} to {Text(max)}";

    private LuaApiArgumentException Wrong(int index, LuaApiParameter parameter, string expected) =>
        new(IsNone(index) && !parameter.Optional
            ? $"{parameter.Name} is missing (expected {expected})"
            : $"{parameter.Name} must be {expected}, got {DescribeValue(index)}");

    private string DescribeValue(int index) => Lua.Type(index) switch
    {
        LuaType.None or LuaType.Nil => "nil",
        LuaType.String => $"the string \"{Truncate(Lua.ToString(index, false) ?? string.Empty)}\"",
        LuaType.Number => $"the number {Text(Lua.ToNumber(index))}",
        LuaType.Boolean => Lua.ToBoolean(index) ? "true" : "false",
        _ => "a " + TypeName(index) + " value"
    };

    private string TypeName(int index) => Lua.TypeName(Lua.Type(index));

    internal static string Text(double value) => double.IsNaN(value) ? "nan"
        : double.IsPositiveInfinity(value) ? "inf" : double.IsNegativeInfinity(value) ? "-inf"
        : value.ToString("0.##########", CultureInfo.InvariantCulture);

    private static string Truncate(string text) => text.Length <= 40 ? text : text[..40] + "...";

    private static string GuiTypeName(Type type) => type.Name.StartsWith("Gui", StringComparison.Ordinal) ? type.Name[3..] : type.Name;
}

/// <summary>An enum's names (exact case) and values, cached per type.</summary>
internal static class EnumNames<T>
    where T : struct, Enum
{
    public static readonly Dictionary<string, T> ByName = global::System.Enum.GetValues<T>().ToDictionary(v => v.ToString(), StringComparer.Ordinal);

    private static readonly Dictionary<T, string> Names = ByName.ToDictionary(pair => pair.Value, pair => pair.Key);

    public static readonly string List = string.Join(", ", ByName.Keys.Select(k => "\"" + k + "\""));

    public static string NameOf(T value) => Names.TryGetValue(value, out var name) ? name : value.ToString();
}

internal static class LuaStateExtensions
{
    public static void Pop(this LuaState lua, int count) => lua.SetTop(-count - 1);
}

/// <summary>
/// A table argument of named values (e.g. Tween goals), valid only while the call runs: its keys, and each value read
/// as the type the host asks for (with the same checks as an argument of that type).
/// </summary>
public sealed class LuaNamedValues
{
    private readonly LuaApiCall _call;
    private readonly int _index;
    private readonly string _name;

    internal LuaNamedValues(LuaApiCall call, int index, string name, IReadOnlyList<string> keys)
    {
        _call = call;
        _index = index;
        _name = name;
        Keys = keys;
    }

    /// <summary>The table's keys, sorted.</summary>
    public IReadOnlyList<string> Keys { get; }

    /// <summary>The value of a key as <paramref name="type"/> (an error naming the key when it is not one).</summary>
    public object Read(string key, Type type)
    {
        var lua = _call.Lua;
        lua.PushString(key);
        lua.RawGet(_index);
        try
        {
            return _call.ReadAs(type, lua.GetTop(), new LuaApiParameter($"{_name}.{key}", type.Name, false, null, string.Empty, double.NaN, double.NaN, 0, false, type, null));
        }
        finally
        {
            lua.Pop(1);
        }
    }
}
