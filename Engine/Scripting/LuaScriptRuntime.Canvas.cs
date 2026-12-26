using KeraLua;
using Wisko.Engine.Graphics;
using LuaState = KeraLua.Lua;

namespace Wisko.Engine.Scripting;

// Canvas2D's host side: object:AddCanvas and object.Canvas's drawing methods ("cnvadd", "cnvhas", "cnv").
// The sandbox checked that numbers are finite; colours and sizes are checked here. Answers true, value or false,
// message; never throws into Lua.
public sealed partial class LuaScriptRuntime
{
    private static readonly (byte R, byte G, byte B, byte A) CanvasWhite = (255, 255, 255, 255);
    private static readonly (byte R, byte G, byte B, byte A) CanvasClear = (0, 0, 0, 0);

    private int HostCanvas(LuaState lua, string request, World.Part part, string op)
    {
        switch (request)
        {
            case "cnvadd":
            {
                var width = lua.ToNumber(4);
                var height = lua.ToNumber(5);
                if (width is < 8 or > Canvas2D.MaxSize || height is < 8 or > Canvas2D.MaxSize)
                {
                    return Refuse(lua, $"AddCanvas: a canvas is 8 to {Canvas2D.MaxSize} pixels wide and high (got {width:0.##} x {height:0.##})");
                }

                var sprite = (part.Sprite ?? new World.PartSprite()) with
                {
                    Texture = null,
                    Text = null,
                    TextBackground = false,
                    Columns = 1,
                    Rows = 1,
                    Frame = 0,
                    LastFrame = 0,
                    Fps = 0f,
                    CanvasWidth = (int)width,
                    CanvasHeight = (int)height
                };
                part.Sprite = sprite.Sanitized();
                part.CanvasImage = new Canvas2D(part.Sprite.CanvasWidth, part.Sprite.CanvasHeight);
                return Accept(lua);
            }

            case "cnvhas":
                lua.PushBoolean(true);
                if (part.Sprite is { IsCanvas: true } s)
                {
                    lua.PushBoolean(true);
                    lua.PushInteger(s.CanvasWidth);
                    lua.PushInteger(s.CanvasHeight);
                    return 4;
                }

                lua.PushBoolean(false);
                return 2;
        }

        if (part.Sprite is not { IsCanvas: true } canvasSprite)
        {
            return Refuse(lua, $"'{part.Name}' is not a canvas (object:AddCanvas(width, height) makes it one)");
        }

        // A canvas saved in the scene gets its picture the first time a script draws on it.
        if (part.CanvasImage is not { } canvas || canvas.Width != canvasSprite.CanvasWidth || canvas.Height != canvasSprite.CanvasHeight)
        {
            canvas = new Canvas2D(canvasSprite.CanvasWidth, canvasSprite.CanvasHeight);
            part.CanvasImage = canvas;
        }

        return CanvasDraw(lua, canvas, op);
    }

    // The drawing call: arguments from stack slot 4 on.
    private int CanvasDraw(LuaState lua, Canvas2D canvas, string op)
    {
        string usage = op switch
        {
            "Clear" => "Clear(color?)",
            "SetPixel" => "SetPixel(x, y, color)",
            "GetPixel" => "GetPixel(x, y)",
            "FillRect" => "FillRect(x, y, width, height, color)",
            "DrawRect" => "DrawRect(x, y, width, height, color, thickness?)",
            "DrawLine" => "DrawLine(x1, y1, x2, y2, color, thickness?)",
            "FillCircle" => "FillCircle(x, y, radius, color)",
            "DrawCircle" => "DrawCircle(x, y, radius, color, thickness?)",
            "DrawText" => "DrawText(text, x, y, size?, color?)",
            "DrawImage" => "DrawImage(path, x, y, width?, height?)",
            _ => string.Empty
        };
        if (usage.Length == 0)
        {
            return Refuse(lua, $"Canvas has no method {op}");
        }

        // Required numbers at the given slots.
        bool Numbers(int from, int count)
        {
            for (var i = 0; i < count; i++)
            {
                if (lua.Type(from + i) != LuaType.Number)
                {
                    return false;
                }
            }

            return true;
        }

        float N(int at) => (float)lua.ToNumber(at);
        float Optional(int at, float fallback) => lua.Type(at) == LuaType.Number ? (float)lua.ToNumber(at) : fallback;
        int BadArguments() => Refuse(lua, $"canvas:{usage}: x, y and sizes are numbers (pixels from the top left)");

        // A colour at the slot ("#RRGGBB" or "#RRGGBBAA"; the fallback when nil, or an error when there is none).
        bool Color(int at, (byte R, byte G, byte B, byte A)? fallback, out (byte R, byte G, byte B, byte A) color, out int refused)
        {
            refused = 0;
            color = default;
            if (lua.Type(at) is LuaType.Nil or LuaType.None && fallback is { } f)
            {
                color = f;
                return true;
            }

            if (lua.Type(at) == LuaType.String && Canvas2D.TryParseColor(lua.ToString(at, false) ?? string.Empty, out color))
            {
                return true;
            }

            refused = Refuse(lua, $"canvas:{usage}: a colour is \"#RRGGBB\" or \"#RRGGBBAA\" (e.g. \"#FF8800\")");
            return false;
        }

        int refused;
        (byte R, byte G, byte B, byte A) c;
        switch (op)
        {
            case "Clear":
                if (!Color(4, CanvasClear, out c, out refused))
                {
                    return refused;
                }

                canvas.Clear(c);
                return Accept(lua);
            case "SetPixel":
                if (!Numbers(4, 2))
                {
                    return BadArguments();
                }

                if (!Color(6, null, out c, out refused))
                {
                    return refused;
                }

                canvas.SetPixel((int)MathF.Floor(N(4)), (int)MathF.Floor(N(5)), c);
                return Accept(lua);
            case "GetPixel":
            {
                if (!Numbers(4, 2))
                {
                    return BadArguments();
                }

                var p = canvas.GetPixel((int)MathF.Floor(N(4)), (int)MathF.Floor(N(5)));
                lua.PushBoolean(true);
                lua.PushString($"#{p.R:X2}{p.G:X2}{p.B:X2}{p.A:X2}");
                return 2;
            }

            case "FillRect" or "DrawRect":
                if (!Numbers(4, 4))
                {
                    return BadArguments();
                }

                if (!Color(8, null, out c, out refused))
                {
                    return refused;
                }

                if (op == "FillRect")
                {
                    canvas.FillRect(N(4), N(5), N(6), N(7), c);
                }
                else
                {
                    canvas.DrawRect(N(4), N(5), N(6), N(7), c, global::System.Math.Clamp(Optional(9, 1f), 1f, 256f));
                }

                return Accept(lua);
            case "DrawLine":
                if (!Numbers(4, 4))
                {
                    return BadArguments();
                }

                if (!Color(8, null, out c, out refused))
                {
                    return refused;
                }

                canvas.DrawLine(N(4), N(5), N(6), N(7), c, global::System.Math.Clamp(Optional(9, 1f), 0.5f, 256f));
                return Accept(lua);
            case "FillCircle" or "DrawCircle":
                if (!Numbers(4, 3))
                {
                    return BadArguments();
                }

                if (!Color(7, null, out c, out refused))
                {
                    return refused;
                }

                canvas.Circle(N(4), N(5), global::System.Math.Clamp(N(6), 0f, 4096f), c, op == "FillCircle", global::System.Math.Clamp(Optional(8, 1f), 0.5f, 256f));
                return Accept(lua);
            case "DrawText":
            {
                if (lua.Type(4) != LuaType.String && lua.Type(4) != LuaType.Number)
                {
                    return Refuse(lua, $"canvas:{usage}: the text comes first");
                }

                var text = lua.ToString(4, false) ?? string.Empty;
                if (text.Length > World.PartSprite.MaxTextLength)
                {
                    text = text[..World.PartSprite.MaxTextLength];
                }

                if (!Numbers(5, 2))
                {
                    return BadArguments();
                }

                if (!Color(8, CanvasWhite, out c, out refused))
                {
                    return refused;
                }

                canvas.DrawText(text, N(5), N(6), (int)MathF.Round(global::System.Math.Clamp(Optional(7, 16f), 4f, 256f)), c);
                return Accept(lua);
            }

            case "DrawImage":
            {
                if (lua.Type(4) != LuaType.String)
                {
                    return Refuse(lua, $"canvas:{usage}: the image comes first, as a project path (e.g. \"Assets/Textures/logo.png\")");
                }

                var path = (lua.ToString(4, false) ?? string.Empty).Trim().Replace('\\', '/');
                if (ParticleTextureProblem(path) is { } problem)
                {
                    return Refuse(lua, "canvas:DrawImage: " + problem.Replace("particle textures", "canvas images", StringComparison.Ordinal));
                }

                if (_options.ProjectRoot is not { } root)
                {
                    return Refuse(lua, "canvas:DrawImage: project images are not available here (no project)");
                }

                var full = Path.GetFullPath(Path.Combine(root, path));
                if (!full.StartsWith(Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase) || !File.Exists(full))
                {
                    return Refuse(lua, $"canvas:DrawImage: there is no image \"{path}\" in the project");
                }

                if (!Numbers(5, 2))
                {
                    return BadArguments();
                }

                if (!canvas.DrawImage(full, path, N(5), N(6), Optional(7, 0f), Optional(8, 0f), out var error))
                {
                    return Refuse(lua, $"canvas:DrawImage: \"{path}\" could not be read ({error})");
                }

                return Accept(lua);
            }
        }

        return Refuse(lua, $"Canvas has no method {op}");
    }
}
