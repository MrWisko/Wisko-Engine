using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.InteropServices;
using KeraLua;
using Wisko.Engine.Gui;
using LuaState = KeraLua.Lua;
using WVector3 = Wisko.Engine.Math.Vector3;

namespace Wisko.Engine.Scripting.Api;

internal delegate int LuaApiInvoker(LuaApiCall call);

/// <summary>
/// Binds the <see cref="LuaApiModel"/> into one Lua runtime. Lua reaches every bound member through one host function,
/// <c>hostApi(index, ...)</c>: the index picks the member, whose invoker (an expression tree, interpreted for its first
/// few calls and then compiled; never reflection per call) reads the arguments with <see cref="LuaApiCall"/>, calls the C# member and pushes
/// its results. A failure never raises a Lua error from C#: the call answers (FAIL, message) and the trusted Lua wrapper
/// (api.lua) raises it at the script's line. Objects of [LuaType] classes reach Lua as handles: a locked userdata holding
/// a number that the binder looks up again on every use (a handle never points at freed memory; the same object always
/// gets the same handle, so == and table keys work).
/// </summary>
internal sealed class LuaApiBinder
{
    /// <summary>The index of the connection operations (Connected / Disconnect of API connections).</summary>
    public const int ConnectionOperations = 0;

    private const int NoReference = LuaScriptInstance.NoReference;

    // A pointer value no Lua value can equal (scripts cannot make light userdata): the "failed" marker.
    internal static readonly IntPtr FailMarker = new(0x5749534B); // "WISK"

    private readonly List<Binding?> _bindings = [null];
    private readonly Dictionary<Type, HandleType> _handleTypes = [];
    private readonly Dictionary<long, object> _handles = [];
    private readonly Dictionary<object, long> _handleIds = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Type, StructBinding> _structs = [];
    private readonly LuaApiCall _call;
    private long _nextHandle;
    private int _sweepThreshold = 256;

    public LuaApiBinder(LuaApiModel model, LuaApiContext context)
    {
        Model = model;
        Context = context;
        _call = new LuaApiCall(this);
        foreach (var table in model.Tables)
        {
            if (table.Kind == LuaApiTableKind.Type && table.Implementation == LuaImplementation.Host)
            {
                _handleTypes[table.ClrType] = new HandleType(table.Name);
            }
        }
    }

    public LuaApiModel Model { get; }

    public LuaApiContext Context { get; }

    /// <summary>Handles alive in the binder's table (diagnostics).</summary>
    public int HandleCount => _handles.Count;

    /// <summary>Members compiled so far (diagnostics: compilation is lazy).</summary>
    public int CompiledCount => _bindings.Count(binding => binding?.Invoker is not null);

    /// <summary>Members bound (diagnostics).</summary>
    public int BindingCount => _bindings.Count - 1;

    internal int Vector2Metatable { get; private set; } = NoReference;

    internal int Vector3Metatable { get; private set; } = NoReference;

    internal int Vector4Metatable { get; private set; } = NoReference;

    internal int QuaternionMetatable { get; private set; } = NoReference;

    internal int ColorMetatable { get; private set; } = NoReference;

    internal int Dim2Metatable { get; private set; } = NoReference;

    private int _elementIds = NoReference;
    private int _objectIds = NoReference;
    private int _handleCache = NoReference;

    // ---------------------------------------------------------------------------------------------------------------
    // Setup

    /// <summary>
    /// Pushes the description api.lua builds the API from: for each table its functions, values (static properties),
    /// methods and fields (instance members), each with its binding index, result count and the conversions the Lua side
    /// applies (g: GUI element Id, o: scene object Id, c: connection Id; G / O: lists of them; v: as is).
    /// </summary>
    public void PushSpec(LuaState lua)
    {
        var hostTables = Model.Tables.Where(table => table.Implementation == LuaImplementation.Host).ToList();
        lua.CreateTable(hostTables.Count, 0);
        var position = 0;
        foreach (var table in hostTables)
        {
            lua.CreateTable(0, 8);
            SetString(lua, "name", table.Name);
            SetString(lua, "kind", table.Kind switch { LuaApiTableKind.Module => "module", LuaApiTableKind.Type => "type", _ => "extension" });
            lua.PushBoolean(table.Extends);
            lua.SetField(-2, "extends");
            if (table.Kind == LuaApiTableKind.Extension)
            {
                SetString(lua, "appliesTo", AppliesTo(table));
            }

            var statics = table.Functions.Where(f => !f.IsMethod).ToList();
            var methods = table.Functions.Where(f => f.IsMethod).ToList();
            var values = table.Properties.Where(p => p.Implementation == LuaImplementation.Host && p.IsStatic).ToList();
            var fields = table.Properties.Where(p => p.Implementation == LuaImplementation.Host && !p.IsStatic).ToList();
            PushFunctions(lua, "functions", statics.Where(f => f.Implementation == LuaImplementation.Host).ToList(), table);
            PushFunctions(lua, "methods", methods.Where(f => f.Implementation == LuaImplementation.Host).ToList(), table);
            PushProperties(lua, "values", values, table);
            PushProperties(lua, "fields", fields, table);
            lua.RawSetInteger(-2, ++position);
        }
    }

    private void PushFunctions(LuaState lua, string key, List<LuaApiFunction> functions, LuaApiTable table)
    {
        lua.CreateTable(functions.Count, 0);
        for (var i = 0; i < functions.Count; i++)
        {
            var function = functions[i];
            var index = Add(new Binding(function.DisplayName, function, null, false, table));
            lua.CreateTable(0, 6);
            SetString(lua, "name", function.Name);
            lua.PushInteger(index);
            lua.SetField(-2, "index");
            lua.PushInteger(function.ReturnTypes.Count);
            lua.SetField(-2, "results");
            SetString(lua, "convert", Conversions(function.Method.ReturnType, function.ReturnTypes.Count));
            var vectors = function.Parameters.Select((p, n) => (p, n)).Where(x => x.p.LuaType.TrimEnd('?') == "Vector3").Select(x => x.n + 1).ToList();
            if (vectors.Count > 0)
            {
                lua.CreateTable(vectors.Count, 0);
                for (var v = 0; v < vectors.Count; v++)
                {
                    lua.PushInteger(vectors[v]);
                    lua.RawSetInteger(-2, v + 1);
                }

                lua.SetField(-2, "vectors");
            }

            if (function.Deprecated is { } replacement)
            {
                SetString(lua, "deprecated", replacement);
            }

            lua.RawSetInteger(-2, i + 1);
        }

        lua.SetField(-2, key);
    }

    private void PushProperties(LuaState lua, string key, List<LuaApiProperty> properties, LuaApiTable table)
    {
        lua.CreateTable(properties.Count, 0);
        for (var i = 0; i < properties.Count; i++)
        {
            var property = properties[i];
            lua.CreateTable(0, 4);
            SetString(lua, "name", property.Name);
            lua.PushInteger(Add(new Binding($"{table.Name}.{property.Name}", null, property, false, table)));
            lua.SetField(-2, "get");
            if (!property.ReadOnly)
            {
                lua.PushInteger(Add(new Binding($"{table.Name}.{property.Name}", null, property, true, table)));
                lua.SetField(-2, "set");
            }

            SetString(lua, "convert", Conversions(property.ValueType, 1));
            if (property.LuaType.TrimEnd('?') == "Vector3")
            {
                lua.PushBoolean(true);
                lua.SetField(-2, "vector");
            }

            lua.RawSetInteger(-2, i + 1);
        }

        lua.SetField(-2, key);
    }

    /// <summary>Reads what api.lua handed back (the value metatables and the weak tables): the table on top of the stack.</summary>
    public void ReadExports(LuaState lua)
    {
        Vector2Metatable = RefField(lua, "Vector2");
        Vector3Metatable = RefField(lua, "Vector3");
        Vector4Metatable = RefField(lua, "Vector4");
        QuaternionMetatable = RefField(lua, "Quaternion");
        ColorMetatable = RefField(lua, "Color");
        Dim2Metatable = RefField(lua, "Dim2");
        _elementIds = RefField(lua, "elementIds");
        _objectIds = RefField(lua, "objectIds");
        _handleCache = RefField(lua, "handleCache");
        lua.GetField(-1, "handleMetatables");
        foreach (var (type, handle) in _handleTypes)
        {
            lua.GetField(-1, handle.Name);
            handle.Metatable = lua.Type(-1) == LuaType.Table ? lua.Ref(LuaRegistry.Index) : PopNoReference(lua);
            if (handle.Metatable == NoReference)
            {
                throw new InvalidOperationException($"Lua API: api.lua made no metatable for {handle.Name} ({type.Name})");
            }
        }

        lua.Pop(1);
    }

    private static int PopNoReference(LuaState lua)
    {
        lua.Pop(1);
        return NoReference;
    }

    private static int RefField(LuaState lua, string key)
    {
        lua.GetField(-1, key);
        if (lua.Type(-1) != LuaType.Table)
        {
            lua.Pop(1);
            throw new InvalidOperationException($"Lua API: api.lua exported no {key}");
        }

        return lua.Ref(LuaRegistry.Index);
    }

    private int Add(Binding binding)
    {
        _bindings.Add(binding);
        return _bindings.Count - 1;
    }

    private static void SetString(LuaState lua, string key, string value)
    {
        lua.PushString(value);
        lua.SetField(-2, key);
    }

    // "all", or the element types (by name) an extension's members apply to.
    private static string AppliesTo(LuaApiTable table)
    {
        var type = table.ClrType;
        if (type.IsAbstract && type.IsSealed)
        {
            // A static class: by its members' self parameter (they must agree).
            type = table.Functions.Select(f => f.Method.GetParameters().FirstOrDefault(p => p.ParameterType != typeof(LuaApiContext))?.ParameterType)
                .Concat(table.Properties.Select(p => (Type?)p.SelfType))
                .FirstOrDefault(t => t is not null) ?? typeof(GuiElement);
        }

        if (typeof(GuiElement).IsAssignableFrom(type))
        {
            if (type == typeof(GuiElement))
            {
                return "all";
            }

            return string.Join(",", Enum.GetValues<GuiElementType>().Where(t => type.IsAssignableFrom(GuiElementClrType(t))).Select(t => t.ToString()));
        }

        return "all";
    }

    internal static Type GuiElementClrType(GuiElementType type) => GuiElementFactory.ClrTypeOf(type);

    // One character per result.
    private string Conversions(Type returnType, int count)
    {
        if (count == 0)
        {
            return string.Empty;
        }

        if (returnType.IsGenericType && returnType.FullName!.StartsWith("System.ValueTuple`", StringComparison.Ordinal))
        {
            return string.Concat(returnType.GetGenericArguments().Select(Conversion));
        }

        return Conversion(returnType).ToString();
    }

    private static char Conversion(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (typeof(GuiElement).IsAssignableFrom(type))
        {
            return 'g';
        }

        if (typeof(IScriptObject).IsAssignableFrom(type))
        {
            return 'o';
        }

        if (type == typeof(LuaConnection))
        {
            return 'c';
        }

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
        {
            var item = type.GetGenericArguments()[0];
            return typeof(GuiElement).IsAssignableFrom(item) ? 'G' : typeof(IScriptObject).IsAssignableFrom(item) ? 'O' : 'v';
        }

        return 'v';
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Calls

    /// <summary>
    /// The body of <c>hostApi(index, ...)</c>. Answers the member's results, or (FAIL, message) for a wrong argument or
    /// anything the member refused; never throws and never raises a Lua error.
    /// </summary>
    public int Dispatch(LuaState lua)
    {
        var top = lua.GetTop();
        Binding? binding = null;
        try
        {
            if (lua.Type(1) != LuaType.Number || !lua.IsInteger(1))
            {
                return Fail(lua, top, "internal API call without an index");
            }

            var index = lua.ToInteger(1);
            if (index == ConnectionOperations)
            {
                return ConnectionOperation(lua);
            }

            if (index <= 0 || index >= _bindings.Count || _bindings[(int)index] is not { } found)
            {
                return Fail(lua, top, "internal API call with an unknown index");
            }

            binding = found;
            var invoker = binding.Invoker ?? Prepare(binding);
            if (binding.Expression is { } expression && ++binding.Calls >= CompileAfterCalls)
            {
                // Called often enough to be worth compiling (about 0.3 ms once); until then it ran interpreted.
                binding.Invoker = invoker = expression.Compile();
                binding.Expression = null;
            }
            var call = _call;
            var previous = call.Lua;
            call.Begin(lua);
            try
            {
                return invoker(call);
            }
            finally
            {
                if (previous is not null)
                {
                    call.Begin(previous);
                }
            }
        }
        catch (LuaApiArgumentException ex)
        {
            return Fail(lua, top, $"{binding?.DisplayName}: {ex.Message}");
        }
        catch (LuaApiException ex)
        {
            return Fail(lua, top, $"{binding?.DisplayName}: {ex.Message}");
        }
        catch (Exception ex)
        {
            // A bug in API code: a script error (never a crash), logged with the exception so it can be found.
            Console.WriteLine($"[Lua API] {binding?.DisplayName} failed: {ex}");
            return Fail(lua, top, $"{binding?.DisplayName} failed inside the engine ({ex.GetType().Name}: {ex.Message})");
        }
    }

    private static int Fail(LuaState lua, int top, string message)
    {
        lua.SetTop(top);
        lua.PushLightUserData(FailMarker);
        lua.PushString(message);
        return 2;
    }

    // hostApi(0, "connected" | "off", id).
    private int ConnectionOperation(LuaState lua)
    {
        var operation = lua.ToString(2, false);
        var connection = lua.Type(3) == LuaType.Number ? Context.FindConnection(lua.ToInteger(3)) : null;
        switch (operation)
        {
            case "connected":
                lua.PushBoolean(connection is { Connected: true });
                return 1;
            case "off":
                connection?.Disconnect();
                return 0;
            default:
                return 0;
        }
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Handles

    internal string HandleTypeName(Type type) => _handleTypes.TryGetValue(type, out var handle) ? handle.Name : type.Name;

    internal void PushHandle(LuaState lua, object value)
    {
        var type = HandleTypeOf(value.GetType()) ?? throw new InvalidOperationException($"{value.GetType().Name} is not a [LuaType] class");
        if (!_handleIds.TryGetValue(value, out var id))
        {
            id = ++_nextHandle;
            _handleIds.Add(value, id);
            _handles.Add(id, value);
        }

        lua.RawGetInteger(LuaRegistry.Index, _handleCache);
        if (lua.RawGetInteger(-1, id) == LuaType.UserData)
        {
            lua.Remove(-2);
            return;
        }

        lua.Pop(1);
        var block = lua.NewUserData(sizeof(long));
        Marshal.WriteInt64(block, id);
        lua.RawGetInteger(LuaRegistry.Index, type.Metatable);
        lua.SetMetaTable(-2);
        lua.PushCopy(-1);
        lua.RawSetInteger(-3, id);
        lua.Remove(-2);
    }

    internal object? ReadHandle(LuaState lua, int index, Type expected, out string? problem)
    {
        problem = null;
        if (!lua.GetMetaTable(index))
        {
            problem = $"expected a {HandleTypeName(expected)}";
            return null;
        }

        HandleType? matched = null;
        foreach (var (type, handle) in _handleTypes)
        {
            if (!expected.IsAssignableFrom(type))
            {
                continue;
            }

            lua.RawGetInteger(LuaRegistry.Index, handle.Metatable);
            var same = lua.RawEqual(-1, -2);
            lua.Pop(1);
            if (same)
            {
                matched = handle;
                break;
            }
        }

        lua.Pop(1);
        if (matched is null)
        {
            problem = $"expected a {HandleTypeName(expected)}";
            return null;
        }

        var id = Marshal.ReadInt64(lua.ToUserData(index));
        if (!_handles.TryGetValue(id, out var value))
        {
            problem = $"this {matched.Name} no longer exists";
            return null;
        }

        return value;
    }

    /// <summary>The object is gone for good: its handle answers "no longer exists" from now on.</summary>
    public void Forget(object value)
    {
        if (_handleIds.Remove(value, out var id))
        {
            _handles.Remove(id);
        }
    }

    /// <summary>
    /// Lets go of objects no script can reach any more: a handle's userdata no longer in the weak cache was collected,
    /// so nothing in Lua refers to it. Run outside script code, when the table has grown.
    /// </summary>
    public void SweepHandles(LuaState main)
    {
        if (_handles.Count < _sweepThreshold || _handleCache == NoReference)
        {
            return;
        }

        main.RawGetInteger(LuaRegistry.Index, _handleCache);
        var gone = new List<long>();
        foreach (var id in _handles.Keys)
        {
            if (main.RawGetInteger(-1, id) != LuaType.UserData)
            {
                gone.Add(id);
            }

            main.Pop(1);
        }

        main.Pop(1);
        foreach (var id in gone)
        {
            if (_handles.Remove(id, out var value))
            {
                _handleIds.Remove(value);
            }
        }

        _sweepThreshold = global::System.Math.Max(256, _handles.Count * 2);
    }

    private HandleType? HandleTypeOf(Type type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (_handleTypes.TryGetValue(current, out var handle))
            {
                return handle;
            }
        }

        return null;
    }

    internal long? ElementIdOf(LuaState lua, int index) => IdIn(lua, index, _elementIds);

    internal long? ObjectIdOf(LuaState lua, int index) => IdIn(lua, index, _objectIds);

    // wrapper -> Id in one of the prelude's weak tables (raw: no metamethods).
    private static long? IdIn(LuaState lua, int index, int table)
    {
        if (lua.Type(index) != LuaType.Table || table == NoReference)
        {
            return null;
        }

        var absolute = lua.AbsIndex(index);
        lua.RawGetInteger(LuaRegistry.Index, table);
        lua.PushCopy(absolute);
        var type = lua.RawGet(-2);
        long? id = type == LuaType.Number ? lua.ToInteger(-1) : null;
        lua.Pop(2);
        return id;
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Structs

    internal string StructName(Type type) => Model.StructOf(type)?.Name ?? type.Name;

    internal object ReadStruct(LuaApiCall call, int index, Type type, string name)
    {
        var binding = StructBindingOf(type);
        var lua = call.Lua;
        var result = binding.Create();

        // Every key must be one of the fields (a typo is an error, not a silently ignored option).
        lua.PushNil();
        while (lua.Next(index))
        {
            var key = lua.Type(-2) == LuaType.String ? lua.ToString(-2, false) : null;
            lua.Pop(1);
            if (key is null || !binding.Fields.ContainsKey(key))
            {
                lua.Pop(1);
                throw new LuaApiArgumentException($"{name} has no field {(key is null ? "of that kind" : "'" + key + "'")} (fields: {string.Join(", ", binding.Fields.Keys)})");
            }
        }

        foreach (var (key, field) in binding.Fields)
        {
            lua.PushString(key);
            if (lua.RawGet(index) is LuaType.Nil)
            {
                lua.Pop(1);
                continue;
            }

            try
            {
                field.Read(call, lua.GetTop(), result, field.Parameter with { Name = $"{name}.{key}" });
            }
            finally
            {
                lua.Pop(1);
            }
        }

        return result;
    }

    internal void PushStruct(LuaApiCall call, object? value, Type type)
    {
        var lua = call.Lua;
        if (value is null)
        {
            lua.PushNil();
            return;
        }

        var binding = StructBindingOf(type);
        lua.CreateTable(0, binding.Fields.Count);
        foreach (var (key, field) in binding.Fields)
        {
            field.Push(call, value);
            lua.SetField(-2, key);
        }
    }

    private StructBinding StructBindingOf(Type type)
    {
        if (_structs.TryGetValue(type, out var binding))
        {
            return binding;
        }

        var model = Model.StructOf(type) ?? throw new InvalidOperationException($"{type.Name} is not a [LuaStruct] in the manifest");
        var create = Expression.Lambda<Func<object>>(Expression.Convert(Expression.New(type), typeof(object))).Compile();
        var fields = new Dictionary<string, StructField>(StringComparer.Ordinal);
        foreach (var field in model.Fields)
        {
            var parameter = new LuaApiParameter(field.Name, field.LuaType, true, null, field.Summary, field.Min, field.Max, 0, false, field.Property.PropertyType, null);

            // (call, index, target, parameter) => ((T)target).Field = read
            var callParameter = Expression.Parameter(typeof(LuaApiCall), "call");
            var indexParameter = Expression.Parameter(typeof(int), "index");
            var targetParameter = Expression.Parameter(typeof(object), "target");
            var parameterParameter = Expression.Parameter(typeof(LuaApiParameter), "parameter");
            var read = Expression.Lambda<Action<LuaApiCall, int, object, LuaApiParameter>>(
                Expression.Assign(Expression.Property(Expression.Convert(targetParameter, type), field.Property),
                    ReadValue(field.Property.PropertyType, callParameter, indexParameter, parameterParameter)),
                callParameter, indexParameter, targetParameter, parameterParameter).Compile();
            var pushTarget = Expression.Parameter(typeof(object), "target");
            var push = Expression.Lambda<Action<LuaApiCall, object>>(
                PushValue(field.Property.PropertyType, callParameter, Expression.Property(Expression.Convert(pushTarget, type), field.Property)),
                callParameter, pushTarget).Compile();
            fields.Add(field.Name, new StructField(parameter, read, push));
        }

        binding = new StructBinding(create, fields);
        _structs.Add(type, binding);
        return binding;
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Compiling invokers

    private static readonly MethodInfo IsNoneMethod = typeof(LuaApiCall).GetMethod(nameof(LuaApiCall.IsNone))!;

    /// <summary>A member runs interpreted for its first calls, then compiled: building the interpreted form costs a
    /// fraction of compiling, so an interface built once (a menu, a HUD) does not pay to compile every member it touches.</summary>
    private const int CompileAfterCalls = 8;

    private LuaApiInvoker Prepare(Binding binding)
    {
        var expression = Build(binding);
        binding.Expression = expression;
        binding.Calls = 0;
        return binding.Invoker = expression.Compile(preferInterpretation: true);
    }

    private Expression<LuaApiInvoker> Build(Binding binding)
    {
        var call = Expression.Parameter(typeof(LuaApiCall), "call");
        var body = new List<Expression>();
        var variables = new List<ParameterExpression>();
        var stack = 2;

        if (binding.Property is { } property)
        {
            var valueType = property.ValueType;
            Expression? self = property.IsStatic ? null : Expression.Convert(ReadSelf(binding.Table, property.SelfType, call, stack++), property.SelfType);
            var parameter = new LuaApiParameter("value", property.LuaType, false, null, string.Empty, property.Min, property.Max, 0, false, valueType, null);
            if (property.Property is { } info)
            {
                var target = Expression.Property(self, info);
                if (binding.Setter)
                {
                    body.Add(Expression.Assign(target, ReadValue(valueType, call, Expression.Constant(stack), Expression.Constant(parameter))));
                    body.Add(Expression.Constant(0));
                }
                else
                {
                    body.Add(PushValue(valueType, call, target));
                    body.Add(Expression.Constant(1));
                }
            }
            else if (binding.Setter)
            {
                body.Add(Expression.Call(property.Setter!, self!, ReadValue(valueType, call, Expression.Constant(stack), Expression.Constant(parameter))));
                body.Add(Expression.Constant(0));
            }
            else
            {
                body.Add(PushValue(valueType, call, Expression.Call(property.Getter!, self!)));
                body.Add(Expression.Constant(1));
            }

            return Expression.Lambda<LuaApiInvoker>(Expression.Block(body), call);
        }

        var function = binding.Function!;
        var method = function.Method;
        var parameters = method.GetParameters();
        var arguments = new List<Expression>();
        Expression? instance = null;
        var luaParameter = 0;
        var first = 0;

        if (binding.Table.Kind == LuaApiTableKind.Type && !method.IsStatic)
        {
            instance = ReadSelf(binding.Table, method.DeclaringType!, call, stack++);
        }
        else if (binding.Table.Kind == LuaApiTableKind.Extension)
        {
            if (method.IsStatic)
            {
                // The first non-context parameter is self.
                var selfIndex = Array.FindIndex(parameters, p => p.ParameterType != typeof(LuaApiContext));
                first = -1;
                for (var i = 0; i < parameters.Length; i++)
                {
                    if (parameters[i].ParameterType == typeof(LuaApiContext))
                    {
                        arguments.Add(Expression.Property(call, nameof(LuaApiCall.Context)));
                    }
                    else if (i == selfIndex)
                    {
                        arguments.Add(ReadSelf(binding.Table, parameters[i].ParameterType, call, stack++));
                    }
                    else
                    {
                        arguments.Add(ReadArgument(parameters[i], function.Parameters[luaParameter++], call, stack++));
                    }
                }
            }
            else
            {
                instance = ReadSelf(binding.Table, method.DeclaringType!, call, stack++);
            }
        }

        if (first == 0)
        {
            foreach (var parameter in parameters)
            {
                arguments.Add(parameter.ParameterType == typeof(LuaApiContext)
                    ? Expression.Property(call, nameof(LuaApiCall.Context))
                    : ReadArgument(parameter, function.Parameters[luaParameter++], call, stack++));
            }
        }

        var invocation = Expression.Call(instance is null ? null : Expression.Convert(instance, method.DeclaringType!), method, arguments);
        if (method.ReturnType == typeof(void))
        {
            body.Add(invocation);
            body.Add(Expression.Constant(0));
        }
        else if (method.ReturnType.IsGenericType && method.ReturnType.FullName!.StartsWith("System.ValueTuple`", StringComparison.Ordinal))
        {
            var result = Expression.Variable(method.ReturnType, "result");
            variables.Add(result);
            body.Add(Expression.Assign(result, invocation));
            var items = method.ReturnType.GetGenericArguments();
            for (var i = 0; i < items.Length; i++)
            {
                body.Add(PushValue(items[i], call, Expression.Field(result, "Item" + (i + 1))));
            }

            body.Add(Expression.Constant(items.Length));
        }
        else
        {
            body.Add(PushValue(method.ReturnType, call, invocation));
            body.Add(Expression.Constant(1));
        }

        return Expression.Lambda<LuaApiInvoker>(Expression.Block(variables, body), call);
    }

    // Self of an instance member: a handle (types), a GUI element or a scene object (extensions; their wrappers pass the Id).
    private Expression ReadSelf(LuaApiTable table, Type selfType, ParameterExpression call, int stack)
    {
        if (table.Kind == LuaApiTableKind.Type)
        {
            return Expression.Call(call, typeof(LuaApiCall).GetMethod(nameof(LuaApiCall.Handle))!.MakeGenericMethod(selfType), Expression.Constant(stack),
                Expression.Constant(null, typeof(LuaApiParameter)));
        }

        if (typeof(GuiElement).IsAssignableFrom(selfType))
        {
            return Expression.Call(call, typeof(LuaApiCall).GetMethod(nameof(LuaApiCall.SelfElement))!.MakeGenericMethod(selfType), Expression.Constant(stack));
        }

        if (typeof(IScriptObject).IsAssignableFrom(selfType))
        {
            return Expression.Convert(Expression.Call(call, typeof(LuaApiCall).GetMethod(nameof(LuaApiCall.SelfObject))!, Expression.Constant(stack)), selfType);
        }

        throw new InvalidOperationException($"Lua API: {table.Name} extends {selfType.Name}, which has no self conversion");
    }

    private Expression ReadArgument(ParameterInfo info, LuaApiParameter parameter, ParameterExpression call, int stack)
    {
        var type = info.ParameterType;
        var index = Expression.Constant(stack);
        var read = ReadValue(type, call, index, Expression.Constant(parameter));
        if (!parameter.Optional)
        {
            return read;
        }

        var fallback = info.HasDefaultValue && DefaultFor(info) is { } value
            ? Expression.Constant(value, type)
            : (Expression)Expression.Default(type);
        return Expression.Condition(Expression.Call(call, IsNoneMethod, index), fallback, read);
    }

    private static object? DefaultFor(ParameterInfo info)
    {
        var value = info.DefaultValue;
        var type = Nullable.GetUnderlyingType(info.ParameterType) ?? info.ParameterType;
        if (value is null)
        {
            return null;
        }

        return type.IsEnum ? Enum.ToObject(type, value) : Convert.ChangeType(value, type, global::System.Globalization.CultureInfo.InvariantCulture);
    }

    private Expression ReadValue(Type type, Expression call, Expression index, Expression parameter)
    {
        if (Nullable.GetUnderlyingType(type) is { } underlying)
        {
            return Expression.Condition(Expression.Call(call, IsNoneMethod, index), Expression.Default(type),
                Expression.Convert(ReadValue(underlying, call, index, parameter), type));
        }

        string? simple = type switch
        {
            _ when type == typeof(double) => nameof(LuaApiCall.Number),
            _ when type == typeof(float) => nameof(LuaApiCall.Single),
            _ when type == typeof(int) => nameof(LuaApiCall.Int32),
            _ when type == typeof(long) => nameof(LuaApiCall.Int64),
            _ when type == typeof(bool) => nameof(LuaApiCall.Boolean),
            _ when type == typeof(string) => nameof(LuaApiCall.String),
            _ when type == typeof(LuaVector2) => nameof(LuaApiCall.Vector2),
            _ when type == typeof(WVector3) => nameof(LuaApiCall.Vector3),
            _ when type == typeof(LuaVector4) => nameof(LuaApiCall.Vector4),
            _ when type == typeof(LuaQuaternion) => nameof(LuaApiCall.Quaternion),
            _ when type == typeof(LuaColor) => nameof(LuaApiCall.Color),
            _ when type == typeof(GuiColor) => nameof(LuaApiCall.GuiColor),
            _ when type == typeof(GuiRgba) => nameof(LuaApiCall.GuiRgba),
            _ when type == typeof(GuiVector2) => nameof(LuaApiCall.GuiVector2),
            _ when type == typeof(GuiDim2) => nameof(LuaApiCall.Dim2),
            _ when type == typeof(LuaCallback) => nameof(LuaApiCall.Callback),
            _ when type == typeof(LuaNamedValues) => nameof(LuaApiCall.Table),
            _ when type == typeof(object) => nameof(LuaApiCall.Any),
            _ when typeof(IScriptObject) == type => nameof(LuaApiCall.ScriptObject),
            _ => null
        };
        if (simple is not null)
        {
            return Expression.Call(call, typeof(LuaApiCall).GetMethod(simple)!, index, parameter);
        }

        if (type.IsEnum)
        {
            return Expression.Call(call, typeof(LuaApiCall).GetMethod(nameof(LuaApiCall.Enum))!.MakeGenericMethod(type), index, parameter);
        }

        if (typeof(GuiElement).IsAssignableFrom(type))
        {
            return Expression.Call(call, typeof(LuaApiCall).GetMethod(nameof(LuaApiCall.Element))!.MakeGenericMethod(type), index, parameter);
        }

        if (_handleTypes.ContainsKey(type) || _handleTypes.Keys.Any(type.IsAssignableFrom))
        {
            return Expression.Call(call, typeof(LuaApiCall).GetMethod(nameof(LuaApiCall.Handle))!.MakeGenericMethod(type), index, parameter);
        }

        if (Model.StructOf(type) is not null)
        {
            return Expression.Call(call, typeof(LuaApiCall).GetMethod(nameof(LuaApiCall.Struct))!.MakeGenericMethod(type), index, parameter);
        }

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
        {
            var item = type.GetGenericArguments()[0];
            var c = Expression.Parameter(typeof(LuaApiCall), "c");
            var i = Expression.Parameter(typeof(int), "i");
            var p = Expression.Parameter(typeof(LuaApiParameter), "p");
            var reader = Expression.Lambda(typeof(Func<,,,>).MakeGenericType(typeof(LuaApiCall), typeof(int), typeof(LuaApiParameter), item),
                ReadValue(item, c, i, p), c, i, p).Compile();
            return Expression.Call(call, typeof(LuaApiCall).GetMethod(nameof(LuaApiCall.List))!.MakeGenericMethod(item), index, parameter, Expression.Constant(reader));
        }

        throw new InvalidOperationException($"Lua API: no argument conversion for {type.Name}");
    }

    private Expression PushValue(Type type, Expression call, Expression value)
    {
        if (Nullable.GetUnderlyingType(type) is { } underlying)
        {
            var held = Expression.Variable(type, "held");
            return Expression.Block([held], Expression.Assign(held, value), Expression.Condition(Expression.Property(held, "HasValue"),
                PushValue(underlying, call, Expression.Property(held, "Value")),
                Expression.Call(call, typeof(LuaApiCall).GetMethod(nameof(LuaApiCall.PushAny))!, Expression.Constant(null)), typeof(void)));
        }

        if (type.IsEnum)
        {
            return Expression.Call(call, typeof(LuaApiCall).GetMethod(nameof(LuaApiCall.PushEnum))!.MakeGenericMethod(type), value);
        }

        if (typeof(GuiElement).IsAssignableFrom(type))
        {
            return Expression.Call(call, typeof(LuaApiCall).GetMethod(nameof(LuaApiCall.PushElement))!, Expression.Convert(value, typeof(GuiElement)));
        }

        if (typeof(IScriptObject).IsAssignableFrom(type))
        {
            return Expression.Call(call, typeof(LuaApiCall).GetMethod(nameof(LuaApiCall.PushObject))!, Expression.Convert(value, typeof(IScriptObject)));
        }

        if (type == typeof(LuaConnection))
        {
            return Expression.Call(call, typeof(LuaApiCall).GetMethod(nameof(LuaApiCall.PushConnection))!, value);
        }

        if (type == typeof(object))
        {
            return Expression.Call(call, typeof(LuaApiCall).GetMethod(nameof(LuaApiCall.PushAny))!, value);
        }

        if (HandleTypeOf(type) is not null || _handleTypes.Keys.Any(type.IsAssignableFrom))
        {
            return Expression.Call(call, typeof(LuaApiCall).GetMethod(nameof(LuaApiCall.PushHandle))!, Expression.Convert(value, typeof(object)));
        }

        if (Model.StructOf(type) is not null)
        {
            return Expression.Call(call, typeof(LuaApiCall).GetMethod(nameof(LuaApiCall.PushStruct))!.MakeGenericMethod(type), value);
        }

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
        {
            var item = type.GetGenericArguments()[0];
            var c = Expression.Parameter(typeof(LuaApiCall), "c");
            var v = Expression.Parameter(item, "v");
            var pusher = Expression.Lambda(typeof(Action<,>).MakeGenericType(typeof(LuaApiCall), item), PushValue(item, c, v), c, v).Compile();
            return Expression.Call(call, typeof(LuaApiCall).GetMethod(nameof(LuaApiCall.PushList))!.MakeGenericMethod(item), value, Expression.Constant(pusher));
        }

        var push = typeof(LuaApiCall).GetMethod(nameof(LuaApiCall.Push), [type])
            ?? throw new InvalidOperationException($"Lua API: no result conversion for {type.Name}");
        return Expression.Call(call, push, value);
    }

    private sealed class Binding(string displayName, LuaApiFunction? function, LuaApiProperty? property, bool setter, LuaApiTable table)
    {
        public string DisplayName { get; } = displayName;

        public LuaApiFunction? Function { get; } = function;

        public LuaApiProperty? Property { get; } = property;

        public bool Setter { get; } = setter;

        public LuaApiTable Table { get; } = table;

        public LuaApiInvoker? Invoker { get; set; }

        /// <summary>The invoker's expression while it still runs interpreted (null once compiled).</summary>
        public Expression<LuaApiInvoker>? Expression { get; set; }

        public int Calls { get; set; }
    }

    private sealed class HandleType(string name)
    {
        public string Name { get; } = name;

        public int Metatable { get; set; } = NoReference;
    }

    private sealed record StructField(LuaApiParameter Parameter, Action<LuaApiCall, int, object, LuaApiParameter> Read, Action<LuaApiCall, object> Push);

    private sealed record StructBinding(Func<object> Create, Dictionary<string, StructField> Fields);
}
