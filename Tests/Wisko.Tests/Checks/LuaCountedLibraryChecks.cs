using System.Diagnostics;
using System.Globalization;
using System.Text;
using Wisko.Engine.Scripting;

namespace Wisko.Tests.Checks;

// Critical Stability V1: work scripts start in Lua's C library is counted. Lua's pattern matcher runs in C, outside the
// instruction budget, and backtracks: one string.find could hang Play (the editor) for good. Calls whose worst case is
// large now run in a port of the same matcher (LuaPatternMatcher) whose steps count against the budget. table.move,
// and table.insert and table.remove at a position, copy in C as long as a script's numbers (or a __len) say: they now
// run in Lua. Results and errors must be Lua's own: generated cases run through both and are compared.
internal static class LuaCountedLibraryChecks
{
    public static void Run(TestReport report)
    {
        Runaway(report);
        Differential(report);
        Tables(report);
    }

    // A script that would run forever in C must stop as a runaway loop does. False when it did not end at all.
    private static bool Stops(TestReport report, string name, string source)
    {
        ScriptDiagnostic? fault = null;
        var thread = new Thread(() =>
        {
            using var runtime = new LuaScriptRuntime(new LuaScriptRuntimeOptions { Log = _ => { } });
            fault = runtime.LoadString(source, "Runaway.lua").Fault;
        }) { IsBackground = true };
        var clock = Stopwatch.StartNew();
        thread.Start();
        var ended = thread.Join(TimeSpan.FromSeconds(30));
        report.Check($"{name} stops as a runaway loop does (instruction budget), not hanging",
            ended && fault?.Kind == ScriptDiagnosticKind.InstructionBudgetExceeded,
            ended ? $"{clock.Elapsed.TotalSeconds:0.00} s, {fault?.Kind.ToString() ?? "no fault"}" : "still running after 30 s");
        return ended;
    }

    private static void Runaway(TestReport report)
    {
        (string Name, string Source)[] cases =
        [
            ("find", "string.find(('a'):rep(26), ('a*'):rep(26) .. 'b')"),
            ("match (as a method)", "local s = ('a'):rep(40); s:match(('a*'):rep(40) .. 'b')"),
            ("gmatch", "for _ in string.gmatch(('a'):rep(30), ('a?'):rep(30) .. 'b') do end"),
            ("gsub", "string.gsub(('x'):rep(5000), '(.-)(.-)(.-)y', 'z')"),
            ("a single quantifier on a long subject", "string.find(('a'):rep(200000), 'a*b')"),
            ("pcall around it, in a loop", "while true do pcall(string.find, ('a'):rep(26), ('a*'):rep(26) .. 'b') end"),
        ];
        foreach (var (name, source) in cases)
        {
            if (!Stops(report, $"Patterns: a runaway {name}", source))
            {
                return; // the thread cannot be stopped; the rest would only pile up
            }
        }

        // Ordinary work keeps working, through either matcher.
        var normal = Results("""
            local line = "  speed = 42.5  "
            local k, v = line:match("^%s*(%w+)%s*=%s*(.-)%s*$")
            local s = ("key=value;"):rep(2000)
            local count = 0
            for a, b in s:gmatch("(%w+)=(%w+)") do count = count + 1 end
            local out, n = s:gsub("(%w+)=(%w+)", "%2=%1")
            print(k, v, count, n, out:sub(1, 10))
            """, 1e6);
        report.Check("Patterns: ordinary parsing still works (match with captures, gmatch over 2000 pairs, gsub with %2=%1)",
            normal.Count == 1 && normal[0] == "speed\t42.5\t2000\t2000\tvalue=key;", string.Join(" | ", normal));
    }

    // Each generated case runs once through Lua's own matcher and once through the port; every result and error must agree.
    private static void Differential(TestReport report)
    {
        var random = new Random(20261226);
        string[] classes = ["a", "b", "(", ")", ".", "%a", "%d", "%s", "%w", "%p", "%A", "%%", "%.", "[ab]", "[^a]", "[a-c]", "[%a_]", "[]]",
            "[^]]", "%x", "%u", "%l", "%c", "%g", "\u00c8", "[\u0080-\u00ff]", "%(", "x"];
        string[] specials = ["(", ")", "()", "%b()", "%bab", "%f[%w]", "%f[%W]", "%1", "%2", "$"];
        string[] broken = ["[a", "%", "%b", "%f", "(()", "%f%w", "[", "[^", "%z"];
        string[] quantifiers = ["", "", "", "*", "+", "-", "?"];
        const string Alphabet = "aaabbbA19 \t()_.%-]^[$*x\u0001\u00c8\u00ff";

        string Subject()
        {
            var length = random.Next(0, 11);
            var text = new StringBuilder();
            for (var i = 0; i < length; i++)
            {
                text.Append(Alphabet[random.Next(Alphabet.Length)]);
            }

            return text.ToString();
        }

        string Pattern()
        {
            var text = new StringBuilder(random.Next(4) == 0 ? "^" : "");
            var tokens = random.Next(1, 6);
            for (var i = 0; i < tokens; i++)
            {
                var roll = random.Next(20);
                if (roll < 14)
                {
                    text.Append(classes[random.Next(classes.Length)]).Append(quantifiers[random.Next(quantifiers.Length)]);
                }
                else if (roll < 19)
                {
                    text.Append(specials[random.Next(specials.Length)]);
                }
                else
                {
                    text.Append(broken[random.Next(broken.Length)]);
                }
            }

            return text.ToString();
        }

        // Every byte as a decimal escape: the cases' strings reach Lua exactly (bytes from 128 included).
        static string Lua(string text)
        {
            var bytes = Encoding.Latin1.GetBytes(text);
            return "\"" + string.Concat(bytes.Select(b => "\\" + b.ToString("D3", CultureInfo.InvariantCulture))) + "\"";
        }

        string[] inits = ["nil", "1", "2", "-1", "-3", "0", "20", "3"];
        string[] replacements = ["\"<%0>\"", "\"[%1]\"", "\"%2%1\"", "\"%%\"", "\"%x\"", "\"\"", "fn", "tbl", "\"x%\""];
        var cases = new StringBuilder();
        const int Count = 3000;
        for (var i = 0; i < Count; i++)
        {
            var op = random.Next(4);
            var s = Lua(Subject());
            var p = Lua(Pattern());
            cases.Append(op switch
            {
                0 => $"{{ 'find', {s}, {p}, {inits[random.Next(inits.Length)]}, {(random.Next(6) == 0 ? "true" : "nil")} }},\n",
                1 => $"{{ 'match', {s}, {p}, {inits[random.Next(inits.Length)]} }},\n",
                2 => $"{{ 'gmatch', {s}, {p}, {inits[random.Next(inits.Length)]} }},\n",
                _ => $"{{ 'gsub', {s}, {p}, {replacements[random.Next(replacements.Length)]}, {(random.Next(4) == 0 ? random.Next(-1, 3).ToString(CultureInfo.InvariantCulture) : "nil")} }},\n"
            });
        }

        var script = """
            local fn = function(...) return select("#", ...) .. ":" .. table.concat({ ... }, ",") end
            local tbl = setmetatable({ a = "<A>", b = false, ab = 7 }, { __index = function(_, k) if k == "x" then return {} end end })
            local function show(v)
              if type(v) == "string" then return string.format("%q", v) end
              return tostring(v)
            end
            local function run(c)
              local op, s, p, a, b = c[1], c[2], c[3], c[4], c[5]
              if op == "gmatch" then
                local out = {}
                local iterate = string.gmatch(s, p, a)
                for _ = 1, 20 do
                  local r = table.pack(iterate())
                  if r[1] == nil then break end
                  for i = 1, r.n do out[#out + 1] = show(r[i]) end
                  out[#out + 1] = ";"
                end
                return table.concat(out, " ")
              end
              local r = table.pack(string[op](s, p, a, b))
              local out = {}
              for i = 1, r.n do out[i] = show(r[i]) end
              return table.concat(out, " ")
            end
            local cases = {
            CASES}
            for i, c in ipairs(cases) do
              local ok, result = pcall(run, c)
              print(i .. " " .. (ok and "ok " or "error ") .. tostring(result))
            end
            -- Arguments Lua converts or refuses, method calls, and gsub's replacements (no tail calls: the positions count).
            local thing = setmetatable({}, { __name = "Thing" })
            local fixed = {
              function() local r = table.pack(string.find(nil, "a*")) return r end,
              function() local r = table.pack(("x"):find({})) return r end,
              function() local r = table.pack(string.gsub("abc", "b*", true)) return r end,
              function() local r = table.pack(string.find("abc", "b*", 1.5)) return r end,
              function() local r = table.pack(string.find("abc", "b*", "2")) return r end,
              function() local r = table.pack(string.find(123, "2*")) return r end,
              function() local r = table.pack(string.gsub(123, "x*", "y")) return r end,
              function() local r = table.pack(string.gsub("abc", "b*", 5)) return r end,
              function() local r = table.pack(string.gsub(123, "9*", "")) return r end,
              function() local r = table.pack(string.gsub(123, "9+", "y")) return r end,
              function() local r = table.pack(string.gmatch("abc")) return r end,
              function() local r = table.pack(string.match("abc", "(b)%2")) return r end,
              function() local r = table.pack(string.find("a+b", "+b*", nil, true)) return r end,
              function() local r = table.pack(string.gsub("abc", "(b)", "%2")) return r end,
              function() local r = table.pack(("abc"):gsub(".", { a = 1, b = true })) return r end,
              function() local r = table.pack(string.find("abc", "b*", 10)) return r end,
              function() local r = table.pack(string.gsub("abc", "", "-", 2)) return r end,
              function() local r = table.pack(string.find("abc", thing)) return r end,
              function() local r = table.pack(string.gsub("hello world", "%w+", "%0 %0", 1)) return r end,
              function() local r = table.pack(string.find("abc", "b*", 2^63)) return r end,
              function() local r = table.pack(string.gsub("abc", "b*", "x", "1")) return r end,
              function() local r = table.pack(string.gsub("abc", "b*")) return r end,
              function() local r = table.pack(string.match("  key = v  ", "^%s*(%w+)%s*=%s*(.-)%s*$", -11)) return r end,
              function() local r = table.pack(("abc"):match()) return r end,
              function() local r = table.pack(string.gsub("abc", "%w", function(c) return c:upper() .. "." end)) return r end,
              function() local r = table.pack(string.gsub("abc", "%w", function() return {} end)) return r end,
            }
            for i, f in ipairs(fixed) do
              local ok, r = pcall(f)
              local out = {}
              if ok then
                for j = 1, r.n do out[j] = show(r[j]) .. ":" .. type(r[j]) end
              end
              print("fixed " .. i .. " " .. (ok and "ok " .. table.concat(out, " ") or "error " .. tostring(r)))
            end
            """.Replace("CASES", cases.ToString(), StringComparison.Ordinal);

        var native = Results(script, double.PositiveInfinity);
        var counted = Results(script, -1);
        var expected = Count + 26;
        var differences = native.Zip(counted).Where(pair => pair.First != pair.Second).Take(3).ToList();
        var errors = native.Count(line => line.Contains(" error ", StringComparison.Ordinal));
        report.Check($"Patterns: {Count} generated find / match / gmatch / gsub cases and 26 fixed ones (argument errors, methods, conversions, replacements) give Lua's own results and errors through the counted matcher",
            native.Count == expected && counted.Count == expected && differences.Count == 0 && errors > Count / 10,
            differences.Count > 0 ? string.Join(" || ", differences.Select(d => $"Lua: {d.First} / counted: {d.Second}"))
                : $"{native.Count} and {counted.Count} results, {errors} of them errors (malformed patterns, bad captures, bad arguments)");
    }

    private static void Tables(TestReport report)
    {
        (string Name, string Source)[] runaway =
        [
            ("table.move over a huge range", "table.move({}, 1, 100000000000000, 2)"),
            ("table.insert at a position, into a table whose __len is huge", "table.insert(setmetatable({}, { __len = function() return 1e14 end }), 1, true)"),
            ("table.remove at a position, from a table whose __len is huge", "table.remove(setmetatable({}, { __len = function() return 100000000000000 end }), 1)"),
            ("table.move inside pcall, in a loop", "while true do pcall(table.move, {}, 1, 100000000000000, 2) end"),
            ("table.insert at the front of a plain table whose 43 sparse keys make #t 2^40", """
                local t = { 1, 2, 3, 4 }
                for i = 1, 65 do t["k" .. i] = i end
                t[5] = 5
                for k = 3, 40 do t[1 << k] = k end
                assert(#t == 1 << 40, #t)
                table.insert(t, 1, true)
                """),
        ];
        foreach (var (name, source) in runaway)
        {
            if (!Stops(report, $"Tables: {name}", source))
            {
                return;
            }
        }

        var normal = Results("""
            local a = { 1, 2, 3, 4, 5 }
            table.move(a, 1, 3, 3)
            local b = table.move({ 7, 8 }, 1, 2, 1, {})
            table.insert(a, 2, "x")
            table.insert(a, "end")
            local first = table.remove(a, 1)
            local last = table.remove(a)
            print(table.concat(a, ","), table.concat(b, ","), first, last, select("#", table.remove({})))
            """, 1e6);
        report.Check("Tables: ordinary insert, remove and move still work (overlapping move, insert at a position, append, pop)",
            normal.Count == 1 && normal[0] == "x,2,1,2,3\t7,8\t1\tend\t1", string.Join(" | ", normal));

        // Generated calls on plain tables, proxies (whose __len, __index and __newindex log every use) and other values.
        var random = new Random(20261227);
        string[] values =
        [
            "{ 10, 20, 30 }", "{}", "{ 10, nil, 30 }", "{ 'a', 'b', 'c', 'd', 'e', 'f' }", "proxy(3, { 'x', 'y', 'z' })", "proxy(0)",
            "proxy(3.0, { 1, 2, 3 })", "proxy('2', { 1, 2 })", "proxy(2.5)", "proxy(nil)", "proxy({})", "reader()", "'abc'", "42", "nil",
            "setmetatable({ 5, 6 }, twins)", "{ n = 1 }",
        ];
        string[] positions = ["-1", "0", "1", "2", "3", "4", "5", "7", "1.5", "'2'", "'x'", "nil", "true", "math.mininteger", "math.maxinteger"];
        string[] starts = ["-1", "0", "1", "2", "3", "math.mininteger", "1.5", "nil", "'2'"];
        string[] ends = ["-1", "0", "1", "2", "3", "4", "6"];
        string[] targets = ["-1", "0", "1", "2", "3", "6", "math.maxinteger", "1.5", "nil", "'2'"];
        string Pick(string[] from) => from[random.Next(from.Length)];

        var cases = new StringBuilder();
        const int Count = 2000;
        for (var i = 0; i < Count; i++)
        {
            var a = Pick(values);
            var call = random.Next(9) switch
            {
                0 => $"table.insert(A, 'v')",
                1 or 2 => $"table.insert(A, {Pick(positions)}, 'v')",
                3 => random.Next(2) == 0 ? "table.insert(A)" : $"table.insert(A, {Pick(positions)}, 'v', 'w')",
                4 => "table.remove(A)",
                5 => $"table.remove(A, {Pick(positions)})",
                6 => $"table.move(A, {Pick(starts)}, {Pick(ends)}, {Pick(targets)})",
                _ => $"table.move(A, {Pick(starts)}, {Pick(ends)}, {Pick(targets)}, {(random.Next(3) switch { 0 => "A", 1 => "setmetatable({ 9 }, twins)", _ => Pick(values) })})"
            };
            cases.Append($"function() A = {a}; local r = table.pack({call}) return r end,\n");
        }

        var script = """
            local log = {}
            local function note(text) log[#log + 1] = text end
            function proxy(length, store)
              store = store or {}
              return setmetatable({}, {
                __len = function() note("len") return length end,
                __index = function(_, k) note("get " .. tostring(k)) return store[k] end,
                __newindex = function(_, k, v) note("set " .. tostring(k) .. "=" .. tostring(v)) store[k] = v end,
              })
            end
            function reader()
              return setmetatable({ 1, 2 }, { __index = function(_, k) note("read " .. tostring(k)) return k end })
            end
            twins = { __eq = function() note("eq") return true end }
            local function show(v)
              if type(v) == "string" then return string.format("%q", v) end
              if type(v) == "table" then return v == A and "A" or "table" end
              return tostring(v)
            end
            local function dump(t)
              if type(t) ~= "table" then return show(t) end
              local out = {}
              for _, k in ipairs({ math.mininteger, -1, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, math.maxinteger }) do
                local v = rawget(t, k)
                if v ~= nil then out[#out + 1] = tostring(k) .. "=" .. show(v) end
              end
              return "{" .. table.concat(out, " ") .. "}"
            end
            local cases = {
            CASES}
            for i, f in ipairs(cases) do
              log = {}
              local ok, r = pcall(f)
              local out = {}
              if ok then
                for j = 1, r.n do out[j] = show(r[j]) end
              end
              print(i .. " " .. (ok and "ok " .. table.concat(out, " ") or "error " .. tostring(r)) .. " | " .. table.concat(log, ",") .. " | " .. dump(A))
            end
            """.Replace("CASES", cases.ToString(), StringComparison.Ordinal);

        var native = Results(script, double.PositiveInfinity);
        var counted = Results(script, 1e6);
        var differences = native.Zip(counted).Where(pair => pair.First != pair.Second).Take(3).ToList();
        var errors = native.Count(line => line.Contains(" error ", StringComparison.Ordinal));
        report.Check($"Tables: {Count} generated insert / remove / move calls (plain tables, proxies, strings, bad lengths, edge positions) give Lua's own results, accesses and errors",
            native.Count == Count && counted.Count == Count && differences.Count == 0 && errors > Count / 10 && errors < Count * 9 / 10,
            differences.Count > 0 ? string.Join(" || ", differences.Select(d => $"Lua: {d.First} / counted: {d.Second}"))
                : $"{native.Count} and {counted.Count} results, {errors} of them errors");
    }

    // The lines a script printed, with every pattern call above the given worst case sent to the counted matcher
    // (negative: every call; infinite: none, and scripts get Lua's own functions).
    private static List<string> Results(string source, double patternWorkLimit)
    {
        var lines = new List<string>();
        var options = new LuaScriptRuntimeOptions
        {
            InstructionBudget = 5_000_000_000,
            PatternWorkLimit = patternWorkLimit,
            MaxPrintLength = 100_000,
            Log = message =>
            {
                if (message.Kind == ScriptLogKind.Print)
                {
                    lines.Add(message.Text);
                }
                else
                {
                    lines.Add("[" + message.Kind + "] " + message.Text);
                }
            }
        };
        using var runtime = new LuaScriptRuntime(options);
        var instance = runtime.LoadString(source, "Patterns.lua");
        if (instance.Fault is { } fault)
        {
            lines.Add("fault: " + fault.Message);
        }

        return lines;
    }
}
