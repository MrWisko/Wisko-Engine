using Wisko.Engine.Scripting;
using Wisko.Engine.Scripting.Api;

namespace Wisko.Tests.Checks;

/// <summary>
/// The coverage policy (WISKO-LUA-API-COVERAGE-MATRIX.md): every capability in LuaApiCoverage names Lua that exists,
/// every engine global and member list is classified somewhere, and every gap says why.
/// </summary>
internal static class LuaCoverageChecks
{
    public static void Policy(TestReport report)
    {
        var entries = LuaApiCoverage.Entries;
        var lifecycle = ScriptApiCatalog.Lifecycle.Select(member => member.Name).ToHashSet(StringComparer.Ordinal);
        var tables = ScriptApiCatalog.MemberTables.ToHashSet(StringComparer.Ordinal);
        var enums = LuaApiModel.Current.Enums.Select(item => item.Name).ToHashSet(StringComparer.Ordinal);
        var structs = LuaApiModel.Current.Structs.Select(item => item.Name).ToHashSet(StringComparer.Ordinal);

        var unresolved = new List<string>();
        foreach (var entry in entries)
        {
            foreach (var name in entry.Lua)
            {
                if (!Resolves(name, lifecycle, tables, enums, structs))
                {
                    unresolved.Add($"{entry.Capability}: {name}");
                }
            }
        }

        report.Check("Coverage: every Lua name in the matrix exists in the engine's catalog", unresolved.Count == 0, string.Join("; ", unresolved.Take(12)));

        var named = entries.SelectMany(entry => entry.Lua).Select(name => name.Split('.')[0]).ToHashSet(StringComparer.Ordinal);
        var engineGlobals = ScriptApiCatalog.Globals.Where(global => ScriptApiCatalog.IsEngineGlobal(global.Name) || global.MemberTable is not null)
            .Select(global => global.Name).Where(name => name is not "_G").ToList();
        var unclassifiedGlobals = engineGlobals.Where(name => !named.Contains(name)).ToList();
        report.Check($"Coverage: every engine global is classified in the matrix ({engineGlobals.Count})", unclassifiedGlobals.Count == 0, string.Join(", ", unclassifiedGlobals));
        var unclassifiedTables = tables.Where(table => !named.Contains(table)).OrderBy(name => name, StringComparer.Ordinal).ToList();
        report.Check($"Coverage: every member list (types, handles, libraries) is classified in the matrix ({tables.Count})", unclassifiedTables.Count == 0,
            string.Join(", ", unclassifiedTables));

        var badGaps = entries.Where(entry => entry.Status != LuaCoverageStatus.Exposed && entry.Notes.Trim().Length < 20).Select(entry => entry.Capability).ToList();
        report.Check("Coverage: every partial, missing or withheld capability says why", badGaps.Count == 0, string.Join("; ", badGaps));
        var noNames = entries.Where(entry => entry.Status is LuaCoverageStatus.Exposed or LuaCoverageStatus.Partial && entry.Lua.Length == 0).Select(entry => entry.Capability).ToList();
        report.Check("Coverage: every exposed or partial capability names its Lua", noNames.Count == 0, string.Join("; ", noNames));
        var duplicates = entries.GroupBy(entry => (entry.Area, entry.Capability)).Where(group => group.Count() > 1).Select(group => group.Key.Capability).ToList();
        report.Check("Coverage: capabilities are listed once", duplicates.Count == 0, string.Join("; ", duplicates));
        TestReport.Info("Coverage: " + string.Join(", ", Enum.GetValues<LuaCoverageStatus>().Select(status =>
            $"{LuaApiCoverage.Label(status)} {entries.Count(entry => entry.Status == status)}")));
    }

    private static bool Resolves(string name, HashSet<string> lifecycle, HashSet<string> tables, HashSet<string> enums, HashSet<string> structs)
    {
        var dot = name.IndexOf('.', StringComparison.Ordinal);
        if (dot < 0)
        {
            return lifecycle.Contains(name) || tables.Contains(name) || enums.Contains(name) || structs.Contains(name)
                || ScriptApiCatalog.TryGetGlobal(name, out _);
        }

        var owner = name[..dot];
        var member = name[(dot + 1)..];
        var lists = new List<string> { owner };
        if (ScriptApiCatalog.TryGetGlobal(owner, out var global) && global.MemberTable is { } list)
        {
            lists.Add(list);
        }

        return lists.Any(table => ScriptApiCatalog.GetMembers(table).Any(m => m.Name == member || m.Name == owner + "." + member));
    }
}
