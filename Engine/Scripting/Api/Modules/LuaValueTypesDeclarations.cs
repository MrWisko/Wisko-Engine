using WVector3 = Wisko.Engine.Math.Vector3;

#pragma warning disable IDE0060 // Declarations: parameters document the Lua signature.

namespace Wisko.Engine.Scripting.Api.Modules;

/// <summary>
/// The value types and math helpers implemented in Lua (Engine/Scripting/Lua/api.lua), declared here for the reference,
/// the LuaLS definitions and the editor's completion. Nothing here runs: a test checks that the live sandbox has exactly
/// these members, and the behaviour tests run the Lua.
/// </summary>
public static class LuaValueTypesDeclarations
{
    private static T Lua<T>() => throw new NotSupportedException("implemented in Lua (api.lua)");

    [LuaModule("Vector2", Implementation = LuaImplementation.Lua,
        Summary = "2D vectors (screen positions, sizes, directions): plain tables {x, y} with + - * / and ==. The functions take Vector2 values (any table with numbers x and y works).")]
    [LuaExample("local v = Vector2.new(3, 4)\nprint(Vector2.magnitude(v)) --> 5\nlocal w = v * 2 + Vector2.one")]
    public static class Vector2Declaration
    {
        [LuaFunction("A new vector; no arguments for (0, 0).", Name = "new")]
        public static LuaVector2 New(double x = 0, double y = 0) => Lua<LuaVector2>();

        [LuaFunction("a + b.", Name = "add")]
        public static LuaVector2 Add(LuaVector2 a, LuaVector2 b) => Lua<LuaVector2>();

        [LuaFunction("a - b.", Name = "sub")]
        public static LuaVector2 Sub(LuaVector2 a, LuaVector2 b) => Lua<LuaVector2>();

        [LuaFunction("v times a number.", Name = "mul")]
        public static LuaVector2 Mul(LuaVector2 v, double scale) => Lua<LuaVector2>();

        [LuaFunction("The dot product.", Name = "dot")]
        public static double Dot(LuaVector2 a, LuaVector2 b) => Lua<double>();

        [LuaFunction("The z of the 3D cross product: positive when b is counter-clockwise from a.", Name = "cross")]
        public static double Cross(LuaVector2 a, LuaVector2 b) => Lua<double>();

        [LuaFunction("Its length.", Name = "magnitude")]
        public static double Magnitude(LuaVector2 v) => Lua<double>();

        [LuaFunction("Its length squared (cheaper; for comparisons).", Name = "sqrMagnitude")]
        public static double SqrMagnitude(LuaVector2 v) => Lua<double>();

        [LuaFunction("The same direction with length 1 ((0, 0) stays (0, 0)).", Name = "normalize")]
        public static LuaVector2 Normalize(LuaVector2 v) => Lua<LuaVector2>();

        [LuaFunction("The distance between two points.", Name = "distance")]
        public static double Distance(LuaVector2 a, LuaVector2 b) => Lua<double>();

        [LuaFunction("a + (b - a) * t (t is not clamped).", Name = "lerp")]
        public static LuaVector2 Lerp(LuaVector2 a, LuaVector2 b, double t) => Lua<LuaVector2>();

        [LuaFunction("Degrees from a to b, -180 to 180 (counter-clockwise positive).", Name = "angle")]
        public static double Angle(LuaVector2 a, LuaVector2 b) => Lua<double>();

        [LuaFunction("v turned by degrees (counter-clockwise).", Name = "rotate")]
        public static LuaVector2 Rotate(LuaVector2 v, double degrees) => Lua<LuaVector2>();

        [LuaFunction("v turned 90 degrees counter-clockwise: (-y, x).", Name = "perpendicular")]
        public static LuaVector2 Perpendicular(LuaVector2 v) => Lua<LuaVector2>();

        [LuaFunction("The unit vector at this angle (degrees, 0 = (1, 0)).", Name = "fromAngle")]
        public static LuaVector2 FromAngle(double degrees) => Lua<LuaVector2>();

        [LuaFunction("The smaller of each component.", Name = "min")]
        public static LuaVector2 Min(LuaVector2 a, LuaVector2 b) => Lua<LuaVector2>();

        [LuaFunction("The larger of each component.", Name = "max")]
        public static LuaVector2 Max(LuaVector2 a, LuaVector2 b) => Lua<LuaVector2>();

        [LuaFunction("v shortened to at most maxLength.", Name = "clampMagnitude")]
        public static LuaVector2 ClampMagnitude(LuaVector2 v, double maxLength) => Lua<LuaVector2>();

        [LuaFunction("current moved towards target by at most maxDelta.", Name = "moveTowards")]
        public static LuaVector2 MoveTowards(LuaVector2 current, LuaVector2 target, double maxDelta) => Lua<LuaVector2>();

        [LuaFunction("v mirrored off a surface with this normal (length 1).", Name = "reflect")]
        public static LuaVector2 Reflect(LuaVector2 v, LuaVector2 normal) => Lua<LuaVector2>();

        [LuaProperty("(0, 0), a new value each time.", Name = "zero")]
        public static LuaVector2 Zero => default;

        [LuaProperty("(1, 1).", Name = "one")]
        public static LuaVector2 One => default;

        [LuaProperty("(0, 1).", Name = "up")]
        public static LuaVector2 Up => default;

        [LuaProperty("(0, -1).", Name = "down")]
        public static LuaVector2 Down => default;

        [LuaProperty("(-1, 0).", Name = "left")]
        public static LuaVector2 Left => default;

        [LuaProperty("(1, 0).", Name = "right")]
        public static LuaVector2 Right => default;
    }

    [LuaModule("Vector4", Implementation = LuaImplementation.Lua, Summary = "Four-component vectors: plain tables {x, y, z, w} with + - * / and ==.")]
    public static class Vector4Declaration
    {
        [LuaFunction("A new vector; no arguments for (0, 0, 0, 0).", Name = "new")]
        public static LuaVector4 New(double x = 0, double y = 0, double z = 0, double w = 0) => Lua<LuaVector4>();

        [LuaFunction("The dot product.", Name = "dot")]
        public static double Dot(LuaVector4 a, LuaVector4 b) => Lua<double>();

        [LuaFunction("Its length.", Name = "magnitude")]
        public static double Magnitude(LuaVector4 v) => Lua<double>();

        [LuaFunction("The same direction with length 1.", Name = "normalize")]
        public static LuaVector4 Normalize(LuaVector4 v) => Lua<LuaVector4>();

        [LuaFunction("a + (b - a) * t.", Name = "lerp")]
        public static LuaVector4 Lerp(LuaVector4 a, LuaVector4 b, double t) => Lua<LuaVector4>();

        [LuaFunction("The distance between two points.", Name = "distance")]
        public static double Distance(LuaVector4 a, LuaVector4 b) => Lua<double>();

        [LuaProperty("(0, 0, 0, 0).", Name = "zero")]
        public static LuaVector4 Zero => default;

        [LuaProperty("(1, 1, 1, 1).", Name = "one")]
        public static LuaVector4 One => default;
    }

    [LuaModule("Quaternion", Implementation = LuaImplementation.Lua,
        Summary = "Rotations as quaternions {x, y, z, w}. q * q combines two rotations (the right one first); q * v turns a Vector3. Euler angles are degrees in the convention object Rotation uses, so Quaternion.fromEuler(object.Rotation) is the object's orientation.")]
    [LuaExample("local turn = Quaternion.fromAxisAngle(Vector3.new(0, 1, 0), 90)\nlocal v = turn * Vector3.new(1, 0, 0)")]
    public static class QuaternionDeclaration
    {
        [LuaFunction("A quaternion from four numbers; no arguments for the identity.", Name = "new")]
        public static LuaQuaternion New(double x = 0, double y = 0, double z = 0, double w = 1) => Lua<LuaQuaternion>();

        [LuaFunction("The orientation of an object with this Rotation (degrees): three numbers or a Vector3.", Name = "fromEuler")]
        public static LuaQuaternion FromEuler([LuaParam("X degrees, or a Vector3 of all three", Type = "number|Vector3")] object x, double? y = null, double? z = null) => Lua<LuaQuaternion>();

        [LuaFunction("The Rotation (degrees, each -180 to 180) that draws with this orientation.", Name = "toEuler")]
        public static WVector3 ToEuler(LuaQuaternion q) => Lua<WVector3>();

        [LuaFunction("A turn of degrees about axis.", Name = "fromAxisAngle")]
        public static LuaQuaternion FromAxisAngle(WVector3 axis, double degrees) => Lua<LuaQuaternion>();

        [LuaFunction("The rotation whose forward (0, 0, -1, as object Forward) points along direction, up as close to up (default (0, 1, 0)) as possible.", Name = "lookRotation")]
        public static LuaQuaternion LookRotation(WVector3 direction, WVector3? up = null) => Lua<LuaQuaternion>();

        [LuaFunction("Both rotations (b first, then a): a * b.", Name = "mul")]
        public static LuaQuaternion Mul(LuaQuaternion a, LuaQuaternion b) => Lua<LuaQuaternion>();

        [LuaFunction("v turned by q: q * v.", Name = "rotate")]
        public static WVector3 Rotate(LuaQuaternion q, WVector3 v) => Lua<WVector3>();

        [LuaFunction("The opposite rotation.", Name = "inverse")]
        public static LuaQuaternion Inverse(LuaQuaternion q) => Lua<LuaQuaternion>();

        [LuaFunction("Length 1.", Name = "normalize")]
        public static LuaQuaternion Normalize(LuaQuaternion q) => Lua<LuaQuaternion>();

        [LuaFunction("The dot product.", Name = "dot")]
        public static double Dot(LuaQuaternion a, LuaQuaternion b) => Lua<double>();

        [LuaFunction("Degrees between two orientations (0 to 180).", Name = "angle")]
        public static double Angle(LuaQuaternion a, LuaQuaternion b) => Lua<double>();

        [LuaFunction("Spherical interpolation from a to b (the short way).", Name = "slerp")]
        public static LuaQuaternion Slerp(LuaQuaternion a, LuaQuaternion b, double t) => Lua<LuaQuaternion>();

        [LuaProperty("No rotation (0, 0, 0, 1).", Name = "identity")]
        public static LuaQuaternion Identity => default;
    }

    [LuaModule("Matrix4", Implementation = LuaImplementation.Lua,
        Summary = "4x4 transform matrices: 16 numbers m[1]..m[16], row by row, for column vectors (p' = M * p). M * M combines (the right one first); M * v transforms a point.")]
    public static class Matrix4Declaration
    {
        [LuaFunction("The identity matrix.", Name = "identity")]
        public static LuaMatrix4 Identity() => Lua<LuaMatrix4>();

        [LuaFunction("A matrix from sixteen numbers, row by row.", Name = "new")]
        public static LuaMatrix4 New([LuaParam("sixteen numbers, row by row", Type = "number...")] double values) => Lua<LuaMatrix4>();

        [LuaFunction("A translation.", Name = "translation")]
        public static LuaMatrix4 Translation(WVector3 position) => Lua<LuaMatrix4>();

        [LuaFunction("A scale.", Name = "scale")]
        public static LuaMatrix4 Scale(WVector3 scale) => Lua<LuaMatrix4>();

        [LuaFunction("A rotation from a Quaternion or Euler degrees (a Vector3, as object Rotation).", Name = "rotation")]
        public static LuaMatrix4 Rotation([LuaParam("a Quaternion or Euler degrees", Type = "Quaternion|Vector3")] object rotation) => Lua<LuaMatrix4>();

        [LuaFunction("Translation * rotation * scale.", Name = "fromTRS")]
        public static LuaMatrix4 FromTrs(WVector3 position, [LuaParam("a Quaternion or Euler degrees", Type = "Quaternion|Vector3")] object rotation, WVector3 scale) => Lua<LuaMatrix4>();

        [LuaFunction("a * b.", Name = "mul")]
        public static LuaMatrix4 Mul(LuaMatrix4 a, LuaMatrix4 b) => Lua<LuaMatrix4>();

        [LuaFunction("A point transformed (with the perspective divide).", Name = "transformPoint")]
        public static WVector3 TransformPoint(LuaMatrix4 m, WVector3 point) => Lua<WVector3>();

        [LuaFunction("A direction transformed (no translation).", Name = "transformDirection")]
        public static WVector3 TransformDirection(LuaMatrix4 m, WVector3 direction) => Lua<WVector3>();

        [LuaFunction("Rows and columns swapped.", Name = "transpose")]
        public static LuaMatrix4 Transpose(LuaMatrix4 m) => Lua<LuaMatrix4>();

        [LuaFunction("The inverse, or nil when it has none.", Name = "inverse")]
        public static LuaMatrix4? Inverse(LuaMatrix4 m) => Lua<LuaMatrix4?>();
    }

    [LuaModule("Color", Implementation = LuaImplementation.Lua,
        Summary = "Colours {r, g, b, a}, each 0 to 1. Anywhere the engine takes a colour it also takes \"#RRGGBB\", \"#RRGGBBAA\" or \"#RGB\". + and * (by a number or per channel) and == work.")]
    [LuaExample("local gold = Color.fromRGB(255, 200, 40)\nlabel.TextColor = Color.lerp(gold, Color.white, 0.5)")]
    public static class ColorDeclaration
    {
        [LuaFunction("A colour from r, g, b (and a, default 1), each 0 to 1.", Name = "new")]
        public static LuaColor New(double r, double g, double b, double a = 1) => Lua<LuaColor>();

        [LuaFunction("A colour from 0 to 255 per channel (alpha 0 to 1, default 1).", Name = "fromRGB")]
        public static LuaColor FromRgb(double r, double g, double b, double a = 1) => Lua<LuaColor>();

        [LuaFunction("A colour from \"#RGB\", \"#RRGGBB\" or \"#RRGGBBAA\".", Name = "fromHex")]
        public static LuaColor FromHex(string hex) => Lua<LuaColor>();

        [LuaFunction("A colour from hue (degrees), saturation and value (0 to 1).", Name = "fromHSV")]
        public static LuaColor FromHsv(double h, double s, double v, double a = 1) => Lua<LuaColor>();

        [LuaFunction("Hue (degrees), saturation and value.", Name = "toHSV", ReturnTypes = "number, number, number")]
        public static (double H, double S, double V) ToHsv(LuaColor c) => Lua<(double, double, double)>();

        [LuaFunction("\"#RRGGBB\" (or \"#RRGGBBAA\" when not opaque).", Name = "toHex")]
        public static string ToHex(LuaColor c) => Lua<string>();

        [LuaFunction("a + (b - a) * t per channel.", Name = "lerp")]
        public static LuaColor Lerp(LuaColor a, LuaColor b, double t) => Lua<LuaColor>();

        [LuaFunction("The same colour with another alpha.", Name = "withAlpha")]
        public static LuaColor WithAlpha(LuaColor c, double a) => Lua<LuaColor>();

        [LuaFunction("Lighter (amount > 0, towards white) or darker (amount < 0), -1 to 1.", Name = "brighten")]
        public static LuaColor Brighten(LuaColor c, double amount) => Lua<LuaColor>();

        [LuaProperty("(1, 1, 1).", Name = "white")]
        public static LuaColor White => default;

        [LuaProperty("(0, 0, 0).", Name = "black")]
        public static LuaColor Black => default;

        [LuaProperty("(1, 0, 0).", Name = "red")]
        public static LuaColor Red => default;

        [LuaProperty("(0, 1, 0).", Name = "green")]
        public static LuaColor Green => default;

        [LuaProperty("(0, 0, 1).", Name = "blue")]
        public static LuaColor Blue => default;

        [LuaProperty("(1, 1, 0).", Name = "yellow")]
        public static LuaColor Yellow => default;

        [LuaProperty("(0, 1, 1).", Name = "cyan")]
        public static LuaColor Cyan => default;

        [LuaProperty("(1, 0, 1).", Name = "magenta")]
        public static LuaColor Magenta => default;

        [LuaProperty("(0.5, 0.5, 0.5).", Name = "gray")]
        public static LuaColor Gray => default;

        [LuaProperty("(1, 0.5, 0).", Name = "orange")]
        public static LuaColor Orange => default;

        [LuaProperty("Fully transparent black.", Name = "clear")]
        public static LuaColor Clear => default;
    }

    [LuaModule("Dim2", Implementation = LuaImplementation.Lua,
        Summary = "GUI positions and sizes: a fraction of the parent plus pixels on each axis {xScale, xOffset, yScale, yOffset}. + and - and == work.")]
    [LuaExample("panel.Size = Dim2.new(0.5, 0, 0, 120)  -- half the parent's width, 120 px tall\npanel.Position = Dim2.fromScale(0.5, 0.5)")]
    public static class Dim2Declaration
    {
        [LuaFunction("A Dim2; no arguments for all zeros.", Name = "new")]
        public static Gui.GuiDim2 New(double xScale = 0, double xOffset = 0, double yScale = 0, double yOffset = 0) => Lua<Gui.GuiDim2>();

        [LuaFunction("Pixels only.", Name = "fromOffset")]
        public static Gui.GuiDim2 FromOffset(double x, double y) => Lua<Gui.GuiDim2>();

        [LuaFunction("Fractions of the parent only.", Name = "fromScale")]
        public static Gui.GuiDim2 FromScale(double x, double y) => Lua<Gui.GuiDim2>();

        [LuaFunction("a + (b - a) * t per component.", Name = "lerp")]
        public static Gui.GuiDim2 Lerp(Gui.GuiDim2 a, Gui.GuiDim2 b, double t) => Lua<Gui.GuiDim2>();
    }

    [LuaModule("Easing", Implementation = LuaImplementation.Lua,
        Summary = "Easing curves (the ones Tween uses): Linear, Quad/Cubic/Quart/Sine/Expo/Back In, Out and InOut, ElasticIn/Out, BounceIn/Out.")]
    public static class EasingDeclaration
    {
        [LuaFunction("The eased fraction for t (clamped to 0..1) along the named curve.", Name = "evaluate")]
        public static double Evaluate(string name, double t) => Lua<double>();

        [LuaFunction("Every curve's name, sorted.", Name = "names")]
        public static IReadOnlyList<string> Names() => Lua<IReadOnlyList<string>>();
    }

    [LuaModule("math", Implementation = LuaImplementation.Lua, Extends = true,
        Summary = "Additions to Lua's math library (with math.clamp, math.lerp, math.sign and math.round that the sandbox already adds).")]
    public static class MathAdditionsDeclaration
    {
        [LuaFunction("Where value is between a and b, as a fraction (0 at a, 1 at b; not clamped).", Name = "inverseLerp")]
        public static double InverseLerp(double a, double b, double value) => Lua<double>();

        [LuaFunction("value moved from the range fromMin..fromMax to toMin..toMax (not clamped).", Name = "remap")]
        public static double Remap(double value, double fromMin, double fromMax, double toMin, double toMax) => Lua<double>();

        [LuaFunction("0 below edge0, 1 above edge1, a smooth S-curve between.", Name = "smoothstep")]
        public static double Smoothstep(double edge0, double edge1, double x) => Lua<double>();

        [LuaFunction("current moved towards target by at most maxDelta.", Name = "moveTowards")]
        public static double MoveTowards(double current, double target, double maxDelta) => Lua<double>();

        [LuaFunction("Whether a and b are equal within epsilon (relative to their size; default 1e-6).", Name = "approximately")]
        public static bool Approximately(double a, double b, double epsilon = 1e-6) => Lua<bool>();

        [LuaFunction("value kept in 0..length by wrapping around (math.wrap(370, 360) is 10).", Name = "wrap")]
        public static double Wrap(double value, double length) => Lua<double>();

        [LuaFunction("t bounced back and forth between 0 and length.", Name = "pingPong")]
        public static double PingPong(double t, double length) => Lua<double>();

        [LuaFunction("The shortest difference between two angles in degrees (-180 to 180).", Name = "deltaAngle")]
        public static double DeltaAngle(double current, double target) => Lua<double>();

        [LuaFunction("Interpolates angles in degrees the short way around.", Name = "lerpAngle")]
        public static double LerpAngle(double a, double b, double t) => Lua<double>();

        [LuaFunction("A critically damped spring towards target: the new value and velocity (keep the velocity for the next frame).", Name = "smoothDamp",
            ReturnTypes = "number, number")]
        public static (double Value, double Velocity) SmoothDamp(double current, double target, double velocity, double smoothTime, double deltaTime, double? maxSpeed = null) =>
            Lua<(double, double)>();

        [LuaFunction("Whether x is a number that is neither NaN nor infinite.", Name = "isFinite")]
        public static bool IsFinite(object x) => Lua<bool>();

        [LuaFunction("Whether x is NaN.", Name = "isNaN")]
        public static bool IsNaN(object x) => Lua<bool>();
    }
}
