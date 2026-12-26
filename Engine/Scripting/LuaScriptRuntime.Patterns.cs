using System.Runtime.InteropServices;

namespace Wisko.Engine.Scripting;

public sealed partial class LuaScriptRuntime
{
    // hostPattern(subject, pattern, init, anchors): the sandbox's counted pattern matching (sandbox.lua, "Pattern
    // matching that can be counted"). The first match at or after init (0-based), as Lua's matcher finds it, and only
    // at init when anchors is true and the pattern starts with '^' (which is then not part of it). Gives nil when there
    // is none; start (1-based), end (inclusive), the number of captures and the captures (strings, positions, or false
    // for an unfinished one) when there is one; false and Lua's message for a bad pattern; false and nil when the
    // matcher's steps used up the instruction budget, which is then exceeded. Its steps count as instructions.
    private unsafe int HostPattern(IntPtr state)
    {
        var lua = ThreadOf(state);
        if (lua is null)
        {
            return 0;
        }

        var subject = lua_tolstring(state, 1, out var subjectLength);
        var patternText = lua_tolstring(state, 2, out var patternLength);
        if (subject == IntPtr.Zero || patternText == IntPtr.Zero || subjectLength > int.MaxValue || patternLength > int.MaxValue)
        {
            lua.PushBoolean(false);
            lua.PushString("the pattern and the subject must be strings");
            return 2;
        }

        var source = new ReadOnlySpan<byte>((void*)subject, (int)subjectLength);
        var pattern = new ReadOnlySpan<byte>((void*)patternText, (int)patternLength);
        var init = (int)global::System.Math.Clamp(lua.ToInteger(3), 0, source.Length + 1L);
        var anchor = lua.ToBoolean(4) && pattern.Length > 0 && pattern[0] == '^';
        if (anchor)
        {
            pattern = pattern[1..];
        }

        Span<int> captureInit = stackalloc int[LuaPatternMatcher.MaxCaptures];
        Span<int> captureLength = stackalloc int[LuaPatternMatcher.MaxCaptures];
        var budget = _options.InstructionBudget;
        var matcher = new LuaPatternMatcher(source, pattern, captureInit, captureLength, global::System.Math.Max(0, budget - _instructionsUsed));
        int end, start = -1;
        try
        {
            end = init > source.Length ? -1 : matcher.Search(init, anchor, out start);
        }
        catch (LuaPatternException ex)
        {
            _instructionsUsed += matcher.Steps;
            lua.PushBoolean(false);
            lua.PushString(ex.Message);
            return 2;
        }
        catch (LuaPatternBudgetException)
        {
            // Stopped as a runaway loop would be: the fault says the budget was exceeded.
            _instructionsUsed = global::System.Math.Max(_instructionsUsed, budget);
            _budgetExceeded = true;
            lua.PushBoolean(false);
            lua.PushNil();
            return 2;
        }

        _instructionsUsed += matcher.Steps;
        if (end == -1)
        {
            lua.PushNil();
            return 1;
        }

        var level = matcher.Level;
        if (!lua.CheckStack(3 + level))
        {
            lua.PushBoolean(false);
            lua.PushString("too many captures");
            return 2;
        }

        lua.PushInteger(start + 1);
        lua.PushInteger(end);
        lua.PushInteger(level);
        for (var i = 0; i < level; i++)
        {
            var length = matcher.CaptureLength(i);
            if (length == LuaPatternMatcher.CapPosition)
            {
                lua.PushInteger(matcher.CaptureInit(i) + 1);
            }
            else if (length == LuaPatternMatcher.CapUnfinished)
            {
                lua.PushBoolean(false);
            }
            else
            {
                lua_pushlstring(state, (byte*)subject + matcher.CaptureInit(i), (UIntPtr)length);
            }
        }

        return 3 + level;
    }

    // The subject stays on the stack (argument 1) while the captures are pushed from it, so it cannot be collected.
    [DllImport(LuaMemoryLimit.LuaLibrary, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr lua_tolstring(IntPtr luaState, int index, out UIntPtr length);

    [DllImport(LuaMemoryLimit.LuaLibrary, CallingConvention = CallingConvention.Cdecl)]
    private static extern unsafe IntPtr lua_pushlstring(IntPtr luaState, byte* text, UIntPtr length);
}
