using System.Globalization;

namespace Wisko.Engine.Scripting.Api;

/// <summary>
/// Raised by API code for a problem the script caused (a value it may not use, a thing that is not possible now). The
/// binder turns it into a Lua error at the script's line, prefixed with the function's name; it never reaches the
/// engine. Any other exception from API code is a bug: it also becomes a script error (never a crash), logged with the
/// exception type so it can be found.
/// </summary>
public sealed class LuaApiException(string message) : Exception(message);

/// <summary>A Lua <c>Vector2</c> value (x, y): screen positions, sizes, 2D directions.</summary>
public readonly record struct LuaVector2(double X, double Y)
{
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"Vector2({X:g}, {Y:g})");
}

/// <summary>A Lua <c>Vector4</c> value (x, y, z, w).</summary>
public readonly record struct LuaVector4(double X, double Y, double Z, double W)
{
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"Vector4({X:g}, {Y:g}, {Z:g}, {W:g})");
}

/// <summary>A Lua <c>Quaternion</c> value (x, y, z, w): a rotation.</summary>
public readonly record struct LuaQuaternion(double X, double Y, double Z, double W)
{
    public static LuaQuaternion Identity => new(0, 0, 0, 1);
}

/// <summary>A Lua <c>Matrix4</c> value (documentation only: Matrix4 is implemented in Lua and never crosses into C#).</summary>
public readonly record struct LuaMatrix4;

/// <summary>A Lua <c>Color</c> value: red, green, blue and alpha, each 0 to 1 (not clamped while computing; clamped where
/// the engine stores a colour).</summary>
public readonly record struct LuaColor(double R, double G, double B, double A = 1)
{
    public static LuaColor FromBytes(byte r, byte g, byte b, byte a = 255) => new(r / 255d, g / 255d, b / 255d, a / 255d);

    /// <summary>One channel as a byte, clamped to 0..255 (rounded).</summary>
    public static byte ToByte(double channel) => (byte)System.Math.Round(System.Math.Clamp(double.IsNaN(channel) ? 0 : channel, 0, 1) * 255);

    /// <summary>"#RRGGBB", or "#RRGGBBAA" when not opaque.</summary>
    public string ToHex() => ToByte(A) == 255
        ? $"#{ToByte(R):X2}{ToByte(G):X2}{ToByte(B):X2}"
        : $"#{ToByte(R):X2}{ToByte(G):X2}{ToByte(B):X2}{ToByte(A):X2}";

    /// <summary>"#RGB", "#RRGGBB" or "#RRGGBBAA" (the # optional); false for anything else.</summary>
    public static bool TryParseHex(string? text, out LuaColor color)
    {
        color = default;
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        var hex = text[0] == '#' ? text[1..] : text;
        if (hex.Length == 3)
        {
            hex = string.Concat(hex[0], hex[0], hex[1], hex[1], hex[2], hex[2]);
        }

        if (hex.Length is not (6 or 8) || !uint.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value))
        {
            return false;
        }

        color = hex.Length == 6
            ? FromBytes((byte)(value >> 16), (byte)(value >> 8), (byte)value)
            : FromBytes((byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value);
        return true;
    }
}

/// <summary>
/// A Lua function handed to the host (an event handler, a tween's completion): a registry reference the runtime owns,
/// tied to the script that gave it. It runs only while that script runs (a stopped script's functions are let go),
/// queued to the frame's next safe point, with the same instruction budget and error handling as the script's own
/// functions (an error in it stops its script like any script error).
/// </summary>
public sealed class LuaCallback
{
    internal LuaCallback(LuaApiContext context, LuaScriptInstance owner, int reference)
    {
        Context = context;
        Owner = owner;
        Reference = reference;
    }

    internal LuaApiContext Context { get; }

    internal LuaScriptInstance Owner { get; }

    internal int Reference { get; private set; }

    /// <summary>The script that gave it.</summary>
    public string ScriptName => Owner.Name;

    /// <summary>False once let go (disconnected, or its script stopped).</summary>
    public bool Alive => Reference != LuaScriptInstance.NoReference && Context.IsUsable(Owner);

    /// <summary>Queues a call with these arguments (nil, booleans, numbers, strings, vectors, colours, GUI elements, scene objects).</summary>
    public void Invoke(params object?[] arguments) => Context.Queue(this, arguments);

    /// <summary>Lets go of the function (it never runs again).</summary>
    public void Release()
    {
        if (Reference != LuaScriptInstance.NoReference)
        {
            Context.Unref(Reference);
            Reference = LuaScriptInstance.NoReference;
        }
    }
}
