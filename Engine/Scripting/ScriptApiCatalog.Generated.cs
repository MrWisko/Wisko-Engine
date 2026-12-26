using Wisko.Engine.Scripting.Api;

namespace Wisko.Engine.Scripting;

/// <summary>
/// The catalog's generated part: every module, type and extension of the generated Lua API (<see cref="LuaApiModel"/>)
/// joins the handwritten lists, so completion, highlighting, help and the catalog-vs-sandbox test see one API.
/// </summary>
public static partial class ScriptApiCatalog
{
    private static readonly Lazy<(ScriptApiMember[] Globals, Dictionary<string, ScriptApiMember[]> Tables, HashSet<string> Engine)> Merged =
        new(Merge, LazyThreadSafetyMode.ExecutionAndPublication);

    private static (ScriptApiMember[] Globals, Dictionary<string, ScriptApiMember[]> Tables, HashSet<string> Engine) Merge()
    {
        var model = LuaApiModel.Current;
        var globals = GlobalMembers.ToList();
        var tables = Tables.ToDictionary(pair => pair.Key, pair => pair.Value.ToList(), StringComparer.Ordinal);
        var engine = new HashSet<string>(EngineGlobals, StringComparer.Ordinal);
        foreach (var table in model.Tables)
        {
            // Modules are globals (a module that extends a standard table, like math, adds to it); types and extensions
            // are member lists reached through values.
            // A module whose name already names a handwritten list of values (Vector3: x, y, z) gets "<Name>Library".
            var listName = table.Kind == LuaApiTableKind.Module && !table.Extends && Tables.ContainsKey(table.Name) ? table.Name + "Library" : table.Name;
            if (table.Kind == LuaApiTableKind.Module && !table.Extends && globals.All(global => global.Name != table.Name))
            {
                globals.Add(new ScriptApiMember(table.Name, ScriptApiKind.Object, table.Name, table.Summary, listName));
                engine.Add(table.Name);
            }

            if (!tables.TryGetValue(listName, out var members))
            {
                tables[listName] = members = [];
            }

            foreach (var function in table.Functions)
            {
                if (members.All(member => member.Name != function.Name))
                {
                    members.Add(new ScriptApiMember(function.Name, ScriptApiKind.Function, function.Signature, function.Summary));
                }
            }

            foreach (var property in table.Properties)
            {
                if (members.All(member => member.Name != property.Name))
                {
                    members.Add(new ScriptApiMember(property.Name, ScriptApiKind.Property, property.Name + (property.ReadOnly ? " (read-only)" : string.Empty), property.Summary,
                        tables.ContainsKey(property.LuaType) ? property.LuaType : null));
                }
            }
        }

        return (globals.ToArray(), tables.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray(), StringComparer.Ordinal), engine);
    }
}
