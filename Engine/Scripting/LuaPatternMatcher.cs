namespace Wisko.Engine.Scripting;

/// <summary>A malformed pattern or a capture misuse: the message is Lua's own (lstrlib.c).</summary>
internal sealed class LuaPatternException(string message) : Exception(message);

/// <summary>The steps this call may take are used up (they count against the script's instruction budget).</summary>
internal sealed class LuaPatternBudgetException() : Exception("instruction budget exceeded");

/// <summary>
/// Lua 5.4's pattern matcher (lstrlib.c: match, max_expand, min_expand, the captures, %b and %f), ported line for line
/// so that its work can be counted. Lua's own matcher runs in C, where the instruction budget never applies, and it
/// backtracks: string.find(("a"):rep(26), ("a*"):rep(26) .. "b") would run for longer than anyone waits, freezing the
/// editor (Play runs scripts on its thread). The sandbox sends calls whose worst case is large here instead
/// (sandbox.lua, "Pattern matching that can be counted"). Positions are 0-based; -1 is C's NULL. Reading at the end
/// of the subject or the pattern gives 0, as C reads the strings' terminating NUL.
/// </summary>
internal ref struct LuaPatternMatcher
{
    public const int MaxCaptures = 32;      // LUA_MAXCAPTURES
    public const int CapUnfinished = -1;
    public const int CapPosition = -2;
    private const int MaxCCalls = 200;      // MAXCCALLS
    private const byte Esc = (byte)'%';

    private readonly ReadOnlySpan<byte> _src;
    private readonly ReadOnlySpan<byte> _pat;
    private readonly Span<int> _captureInit;
    private readonly Span<int> _captureLength;
    private readonly long _maxSteps;
    private int _matchDepth;

    /// <param name="source">The subject.</param>
    /// <param name="pattern">Without the anchor ('^'), which <see cref="Search"/> is told about instead.</param>
    /// <param name="captureInit">Room for <see cref="MaxCaptures"/> captures' starts.</param>
    /// <param name="captureLength">Room for as many lengths.</param>
    /// <param name="maxSteps">The steps the search may take before <see cref="LuaPatternBudgetException"/>.</param>
    public LuaPatternMatcher(ReadOnlySpan<byte> source, ReadOnlySpan<byte> pattern, Span<int> captureInit, Span<int> captureLength, long maxSteps)
    {
        _src = source;
        _pat = pattern;
        _captureInit = captureInit;
        _captureLength = captureLength;
        _maxSteps = maxSteps;
    }

    /// <summary>Captures of the last match.</summary>
    public int Level { get; private set; }

    public long Steps { get; private set; }

    public readonly int CaptureInit(int i) => _captureInit[i];

    /// <summary>A length, <see cref="CapPosition"/> or <see cref="CapUnfinished"/>.</summary>
    public readonly int CaptureLength(int i) => _captureLength[i];

    /// <summary>
    /// The first match starting at or after <paramref name="init"/> (only at it when <paramref name="anchor"/>), as
    /// str_find_aux tries them: its end (exclusive) and <paramref name="start"/>; -1 when there is none.
    /// </summary>
    public int Search(int init, bool anchor, out int start)
    {
        var s1 = init;
        do
        {
            Level = 0;
            _matchDepth = MaxCCalls;
            var e = Match(s1, 0);
            if (e != -1)
            {
                start = s1;
                return e;
            }
        }
        while (s1++ < _src.Length && !anchor);

        start = -1;
        return -1;
    }

    private void Step()
    {
        if (++Steps > _maxSteps)
        {
            throw new LuaPatternBudgetException();
        }
    }

    private readonly byte P(int i) => i < _pat.Length ? _pat[i] : (byte)0;

    private readonly byte S(int i) => i < _src.Length ? _src[i] : (byte)0;

    private int Match(int s, int p)
    {
        if (_matchDepth-- == 0)
        {
            throw new LuaPatternException("pattern too complex");
        }

        Step();
        while (p != _pat.Length)
        {
            var c = _pat[p];
            if (c == '(')
            {
                s = P(p + 1) == ')' ? StartCapture(s, p + 2, CapPosition) : StartCapture(s, p + 1, CapUnfinished);
                break;
            }

            if (c == ')')
            {
                s = EndCapture(s, p + 1);
                break;
            }

            if (c == '$' && p + 1 == _pat.Length)
            {
                s = s == _src.Length ? s : -1;
                break;
            }

            if (c == Esc)
            {
                var next = P(p + 1);
                if (next == 'b')
                {
                    s = MatchBalance(s, p + 2);
                    if (s != -1)
                    {
                        p += 4;
                        continue;
                    }

                    break;
                }

                if (next == 'f')
                {
                    p += 2;
                    if (P(p) != '[')
                    {
                        throw new LuaPatternException("missing '[' after '%f' in pattern");
                    }

                    var end = ClassEnd(p);
                    var previous = s == 0 ? (byte)0 : _src[s - 1];
                    if (!MatchBracketClass(previous, p, end - 1) && MatchBracketClass(S(s), p, end - 1))
                    {
                        p = end;
                        continue;
                    }

                    s = -1;
                    break;
                }

                if (next is >= (byte)'0' and <= (byte)'9')
                {
                    s = MatchCapture(s, next);
                    if (s != -1)
                    {
                        p += 2;
                        continue;
                    }

                    break;
                }
            }

            // A single character class with an optional suffix.
            var ep = ClassEnd(p);
            var suffix = P(ep);
            if (!SingleMatch(s, p, ep))
            {
                if (suffix is (byte)'*' or (byte)'?' or (byte)'-')
                {
                    p = ep + 1;
                    continue;
                }

                s = -1;
                break;
            }

            if (suffix == '?')
            {
                var result = Match(s + 1, ep + 1);
                if (result != -1)
                {
                    s = result;
                    break;
                }

                p = ep + 1;
                continue;
            }

            if (suffix == '+')
            {
                s = MaxExpand(s + 1, p, ep);
                break;
            }

            if (suffix == '*')
            {
                s = MaxExpand(s, p, ep);
                break;
            }

            if (suffix == '-')
            {
                s = MinExpand(s, p, ep);
                break;
            }

            s++;
            p = ep;
        }

        _matchDepth++;
        return s;
    }

    private int ClassEnd(int p)
    {
        var c = _pat[p++];
        if (c == Esc)
        {
            if (p == _pat.Length)
            {
                throw new LuaPatternException("malformed pattern (ends with '%')");
            }

            return p + 1;
        }

        if (c == '[')
        {
            if (P(p) == '^')
            {
                p++;
            }

            do
            {
                if (p == _pat.Length)
                {
                    throw new LuaPatternException("malformed pattern (missing ']')");
                }

                if (_pat[p++] == Esc && p < _pat.Length)
                {
                    p++;
                }
            }
            while (P(p) != ']');

            return p + 1;
        }

        return p;
    }

    private readonly bool SingleMatch(int s, int p, int ep)
    {
        if (s >= _src.Length)
        {
            return false;
        }

        int c = _src[s];
        return _pat[p] switch
        {
            (byte)'.' => true,
            Esc => MatchClass(c, P(p + 1)),
            (byte)'[' => MatchBracketClass(c, p, ep - 1),
            var literal => literal == c
        };
    }

    // p is the '[' and ec the ']'.
    private readonly bool MatchBracketClass(int c, int p, int ec)
    {
        var sig = true;
        if (P(p + 1) == '^')
        {
            sig = false;
            p++;
        }

        while (++p < ec)
        {
            if (_pat[p] == Esc)
            {
                p++;
                if (MatchClass(c, P(p)))
                {
                    return sig;
                }
            }
            else if (P(p + 1) == '-' && p + 2 < ec)
            {
                p += 2;
                if (_pat[p - 2] <= c && c <= _pat[p])
                {
                    return sig;
                }
            }
            else if (_pat[p] == c)
            {
                return sig;
            }
        }

        return !sig;
    }

    // The C library's classes in the "C" locale (Lua's string library never sets another): bytes from 128 are in none.
    private static bool MatchClass(int c, int cl)
    {
        bool result;
        switch (cl is >= 'A' and <= 'Z' ? cl + 32 : cl)
        {
            case 'a': result = IsAlpha(c); break;
            case 'c': result = c < 32 || c == 127; break;
            case 'd': result = c is >= '0' and <= '9'; break;
            case 'g': result = c is > 32 and < 127; break;
            case 'l': result = c is >= 'a' and <= 'z'; break;
            case 'p': result = c is > 32 and < 127 && !IsAlpha(c) && c is not (>= '0' and <= '9'); break;
            case 's': result = c == ' ' || c is >= 9 and <= 13; break;
            case 'u': result = c is >= 'A' and <= 'Z'; break;
            case 'w': result = IsAlpha(c) || c is >= '0' and <= '9'; break;
            case 'x': result = c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F'; break;
            default: return cl == c;
        }

        return cl is >= 'A' and <= 'Z' ? !result : result;

        static bool IsAlpha(int c) => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z';
    }

    private int MatchBalance(int s, int p)
    {
        if (p >= _pat.Length - 1)
        {
            throw new LuaPatternException("malformed pattern (missing arguments to '%b')");
        }

        if (S(s) != _pat[p])
        {
            return -1;
        }

        int open = _pat[p], close = _pat[p + 1], depth = 1;
        while (++s < _src.Length)
        {
            Step();
            var c = _src[s];
            if (c == close)
            {
                if (--depth == 0)
                {
                    return s + 1;
                }
            }
            else if (c == open)
            {
                depth++;
            }
        }

        return -1;
    }

    private int MaxExpand(int s, int p, int ep)
    {
        var i = 0;
        while (SingleMatch(s + i, p, ep))
        {
            Step();
            i++;
        }

        while (i >= 0)
        {
            var result = Match(s + i, ep + 1);
            if (result != -1)
            {
                return result;
            }

            i--;
        }

        return -1;
    }

    private int MinExpand(int s, int p, int ep)
    {
        while (true)
        {
            var result = Match(s, ep + 1);
            if (result != -1)
            {
                return result;
            }

            if (!SingleMatch(s, p, ep))
            {
                return -1;
            }

            s++;
        }
    }

    private int StartCapture(int s, int p, int what)
    {
        var level = Level;
        if (level >= MaxCaptures)
        {
            throw new LuaPatternException("too many captures");
        }

        _captureInit[level] = s;
        _captureLength[level] = what;
        Level = level + 1;
        var result = Match(s, p);
        if (result == -1)
        {
            Level--;
        }

        return result;
    }

    private int EndCapture(int s, int p)
    {
        var l = CaptureToClose();
        _captureLength[l] = s - _captureInit[l];
        var result = Match(s, p);
        if (result == -1)
        {
            _captureLength[l] = CapUnfinished;
        }

        return result;
    }

    private readonly int CaptureToClose()
    {
        for (var level = Level - 1; level >= 0; level--)
        {
            if (_captureLength[level] == CapUnfinished)
            {
                return level;
            }
        }

        throw new LuaPatternException("invalid pattern capture");
    }

    private int MatchCapture(int s, int digit)
    {
        var l = digit - '1';
        if (l < 0 || l >= Level || _captureLength[l] == CapUnfinished)
        {
            throw new LuaPatternException($"invalid capture index %{l + 1}");
        }

        // A position capture's length, as C's size_t, is larger than any string: it never matches.
        var length = _captureLength[l];
        if (length == CapPosition || _src.Length - s < length)
        {
            return -1;
        }

        Steps += length;
        return _src.Slice(_captureInit[l], length).SequenceEqual(_src.Slice(s, length)) ? s + length : -1;
    }
}
