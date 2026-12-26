using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Wisko.Engine.Scripting.Api;

/// <summary>
/// The Lua API documentation, generated from the definitions (never written by hand): the Markdown reference, the
/// Lua Language Server definitions (<c>---@meta</c>) for external editors, and JSON metadata for tools. The generated
/// API (<see cref="LuaApiModel"/>) is documented in full (types, limits, defaults, errors, examples); the handwritten
/// part of the sandbox through <see cref="ScriptApiCatalog"/> (signatures and summaries). The checked-in copies under
/// docs/lua-api are compared with these by a test, so documentation cannot drift from the engine.
/// </summary>
public static class LuaApiDocs
{
    /// <summary>The files and where they belong under the repository's docs folder.</summary>
    public static IReadOnlyList<(string Path, Func<string> Generate)> Files { get; } =
    [
        ("lua-api/WISKO-LUA-API-REFERENCE.md", Markdown),
        ("lua-api/wisko.d.lua", LuaLs),
        ("lua-api/wisko-lua-api.json", Json),
        ("lua-api/WISKO-LUA-API-COVERAGE-MATRIX.md", LuaApiCoverage.Markdown),
        ("lua-api/WISKO-GUI-COMPONENT-REFERENCE.md", Wisko.Engine.Gui.GuiComponentDocs.Markdown),
    ];

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // ---- Markdown ----

    public static string Markdown()
    {
        var model = LuaApiModel.Current;
        var md = new StringBuilder();
        md.Append("# Wisko Lua API reference\n\n");
        md.Append("Generated from the engine's API definitions by `Wisko.Tests --generate-lua-api-docs`; do not edit by hand (a test fails when this file and the engine differ). ");
        md.Append("Lua 5.4 in a sandbox: see WISKO-LUA-SECURITY-REPORT.md for what scripts cannot reach.\n\n");
        md.Append("Search this page for a name (`Tween.Create`, `CornerRadius`, `IsKeyDown`). Notation: `a?` is optional; `x|nil` may be nil; ");
        md.Append("ranges are inclusive; every argument is checked and a wrong one is a script error naming it.\n\n");

        md.Append("## Contents\n\n");
        md.Append("- [Globals](#globals)\n- [Lifecycle functions](#lifecycle-functions)\n- [Generated modules](#generated-modules)\n");
        md.Append("- [Generated types](#generated-types)\n- [Extensions of engine values](#extensions-of-engine-values)\n- [Enums](#enums)\n");
        md.Append("- [Structs](#structs)\n- [Handwritten member lists](#handwritten-member-lists)\n\n");

        md.Append("## Globals\n\n| Name | Kind | Summary |\n|---|---|---|\n");
        foreach (var global in ScriptApiCatalog.Globals.OrderBy(g => g.Name, StringComparer.Ordinal))
        {
            md.Append(Inv, $"| `{global.Name}` | {(ScriptApiCatalog.IsBuiltinGlobal(global.Name) ? "Lua standard" : global.Kind.ToString())} | {Cell(global.Summary)} |\n");
        }

        md.Append("\n## Lifecycle functions\n\nFunctions a script defines for the engine to call.\n\n| Function | Summary |\n|---|---|\n");
        foreach (var member in ScriptApiCatalog.Lifecycle)
        {
            md.Append(Inv, $"| `{member.Signature}` | {Cell(member.Summary)} |\n");
        }

        foreach (var (title, kind) in new[] { ("Generated modules", LuaApiTableKind.Module), ("Generated types", LuaApiTableKind.Type), ("Extensions of engine values", LuaApiTableKind.Extension) })
        {
            md.Append(Inv, $"\n## {title}\n");
            if (kind == LuaApiTableKind.Extension)
            {
                md.Append("\nMembers the generated API adds to values the sandbox already has (a GUI element, a scene object). Each section names the element types it applies to.\n");
            }

            foreach (var table in model.Tables.Where(t => t.Kind == kind))
            {
                WriteTable(md, table);
            }
        }

        md.Append("\n## Enums\n\nEnum values are strings (`element.Layout = \"Vertical\"`); a wrong one is an error listing the valid ones.\n");
        foreach (var e in model.Enums)
        {
            md.Append(Inv, $"\n### {e.Name}\n\n{e.Summary}\n\n");
            md.Append(string.Join(", ", e.Values.Select(v => $"`\"{v.Name}\"`"))).Append('\n');
        }

        md.Append("\n## Structs\n\nPlain tables; an unknown field is an error (a misspelt option never goes unnoticed).\n");
        foreach (var s in model.Structs)
        {
            md.Append(Inv, $"\n### {s.Name}\n\n{s.Summary}\n\n| Field | Type | Summary |\n|---|---|---|\n");
            foreach (var field in s.Fields)
            {
                md.Append(Inv, $"| `{field.Name}` | `{field.LuaType}` | {Cell(field.Summary)}{Range(field.Min, field.Max)} |\n");
            }
        }

        md.Append("\n## Handwritten member lists\n\nThe sandbox's own tables (the API before the generated layer, and the Lua standard libraries as the sandbox offers them).\n");
        var generated = model.Tables.Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var listName in ScriptApiCatalog.MemberTables.OrderBy(n => n, StringComparer.Ordinal))
        {
            var members = ScriptApiCatalog.GetMembers(listName);
            if (members.Count == 0)
            {
                continue;
            }

            md.Append(Inv, $"\n### {listName}\n\n");
            if (generated.Contains(listName))
            {
                md.Append("Also documented above, with types.\n\n");
            }

            md.Append("| Member | Kind | Summary |\n|---|---|---|\n");
            foreach (var member in members.OrderBy(m => m.Name, StringComparer.Ordinal))
            {
                md.Append(Inv, $"| `{member.Signature}` | {member.Kind} | {Cell(member.Summary)} |\n");
            }
        }

        return md.ToString();
    }

    private static void WriteTable(StringBuilder md, LuaApiTable table)
    {
        var title = table.Kind == LuaApiTableKind.Extension ? $"{table.Name} ({table.ClrType.Name})" : table.Name;
        md.Append(Inv, $"\n### {title}\n\n");
        if (table.Summary.Length > 0)
        {
            md.Append(table.Summary).Append("\n\n");
        }

        if (table.Kind == LuaApiTableKind.Extension && table.ClrType.Namespace == "Wisko.Engine.Gui")
        {
            md.Append(Inv, $"Applies to: {AppliesTo(table.ClrType)}.\n\n");
        }

        foreach (var example in table.Examples)
        {
            md.Append("```lua\n").Append(example).Append("\n```\n\n");
        }

        if (table.Properties.Count > 0)
        {
            md.Append("| Property | Type | Access | Summary |\n|---|---|---|---|\n");
            foreach (var property in table.Properties)
            {
                var notes = Range(property.Min, property.Max) + (property.Tweenable ? " Tweenable." : string.Empty)
                    + (property.Deprecated is { } use ? $" Deprecated: use {use}." : string.Empty);
                md.Append(Inv, $"| `{property.Name}` | `{property.LuaType}` | {(property.ReadOnly ? "read" : "read/write")} | {Cell(property.Summary)}{notes} |\n");
            }

            md.Append('\n');
        }

        foreach (var function in table.Functions)
        {
            md.Append(Inv, $"#### `{function.Signature}`{(function.IsEvent ? " (event)" : string.Empty)}\n\n");
            if (function.Summary.Length > 0)
            {
                md.Append(function.Summary).Append("\n\n");
            }

            foreach (var parameter in function.Parameters)
            {
                if (parameter.ClrType == typeof(LuaCallback) && function.EventCallback is not null)
                {
                    continue;
                }

                md.Append(Inv, $"- `{parameter.Name}`: `{parameter.LuaType}`");
                if (parameter.Optional)
                {
                    md.Append(parameter.DefaultText is { } text ? $" (optional, default {text})" : " (optional)");
                }

                md.Append(Range(parameter.Min, parameter.Max));
                if (parameter.MaxLength > 0)
                {
                    md.Append(Inv, $" At most {parameter.MaxLength} characters.");
                }

                if (parameter.Summary.Length > 0)
                {
                    md.Append(" — ").Append(parameter.Summary);
                }

                md.Append('\n');
            }

            if (function.EventCallback is { } callback)
            {
                md.Append(Inv, $"- callback: `{callback}`; returns a `Connection` (`:Disconnect()`).\n");
            }
            else if (function.ReturnTypes.Count > 0)
            {
                md.Append(Inv, $"- returns: `{string.Join(", ", function.ReturnTypes)}`{(function.Returns.Length > 0 ? " — " + function.Returns : string.Empty)}\n");
            }

            if (function.Errors is { } errors)
            {
                md.Append("- errors: ").Append(errors).Append('\n');
            }

            if (function.Deprecated is { } replacement)
            {
                md.Append("- deprecated: use ").Append(replacement).Append('\n');
            }

            foreach (var example in function.Examples)
            {
                md.Append("\n```lua\n").Append(example).Append("\n```\n");
            }

            md.Append('\n');
        }
    }

    // Which GUI element types an extension class applies to (a class and its subclasses).
    private static string AppliesTo(Type type)
    {
        var names = Gui.GuiElementFactory.Names
            .Where(name => Gui.GuiElementFactory.TryParse(name, out var elementType) && type.IsAssignableFrom(Gui.GuiElementFactory.ClrTypeOf(elementType)))
            .ToList();
        return names.Count == Gui.GuiElementFactory.Names.Count ? "every element type" : string.Join(", ", names);
    }

    private static string Range(double min, double max) =>
        double.IsNaN(min) && double.IsNaN(max) ? string.Empty : " Range: " + LuaApiCall.RangeText(min, max) + ".";

    private static string Cell(string text) => text.Replace("|", "\\|", StringComparison.Ordinal).Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);

    // ---- Lua Language Server definitions ----

    public static string LuaLs()
    {
        var model = LuaApiModel.Current;
        var lua = new StringBuilder();
        lua.Append("---@meta wisko\n");
        lua.Append("-- Wisko Lua API definitions for the Lua Language Server (sumneko / LuaLS), generated from the engine's API definitions\n");
        lua.Append("-- by `Wisko.Tests --generate-lua-api-docs`; do not edit. Add this file's folder to \"workspace.library\" in .luarc.json.\n\n");

        foreach (var e in model.Enums)
        {
            lua.Append(Inv, $"---{Line(e.Summary)}\n---@alias {e.Name} {string.Join("|", e.Values.Select(v => $"\"{v.Name}\""))}\n\n");
        }

        foreach (var s in model.Structs)
        {
            lua.Append(Inv, $"---{Line(s.Summary)}\n---@class {s.Name}\n");
            foreach (var field in s.Fields)
            {
                lua.Append(Inv, $"---@field {field.Name}? {LsType(field.LuaType)} {Line(field.Summary)}\n");
            }

            lua.Append('\n');
        }

        // Handwritten lists first (their members typed loosely; members the generated API defines are typed below).
        var typed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var table in model.Tables)
        {
            foreach (var name in table.Functions.Select(f => f.Name).Concat(table.Properties.Select(p => p.Name)))
            {
                typed.Add(ListName(table) + "." + name);
            }
        }

        var classes = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var listName in ScriptApiCatalog.MemberTables)
        {
            var lines = classes[listName] = [];
            foreach (var member in ScriptApiCatalog.GetMembers(listName))
            {
                if (typed.Contains(listName + "." + member.Name))
                {
                    continue;
                }

                lines.Add(member.Kind == ScriptApiKind.Function
                    ? $"---@field {member.Name} function {Line(member.Signature + ": " + member.Summary)}"
                    : $"---@field {member.Name} {member.MemberTable ?? "any"} {Line(member.Summary)}");
            }
        }

        foreach (var table in model.Tables)
        {
            var name = ListName(table);
            if (!classes.TryGetValue(name, out var lines))
            {
                classes[name] = lines = [];
            }

            foreach (var property in table.Properties)
            {
                lines.Add($"---@field {property.Name} {LsType(property.LuaType)} {Line(property.Summary)}");
            }

            foreach (var function in table.Functions)
            {
                var parameters = new List<string>();
                if (function.IsMethod)
                {
                    parameters.Add($"self: {name}");
                }

                parameters.AddRange(function.Parameters.Select(p => $"{p.Name}{(p.Optional ? "?" : string.Empty)}: {(p.ClrType == typeof(LuaCallback) && function.EventCallback is { } signature ? LsCallback(signature) : LsType(p.LuaType))}"));

                var returns = function.EventCallback is not null ? "Connection" : function.ReturnTypes.Count == 0 ? null : string.Join(", ", function.ReturnTypes.Select(LsType));
                lines.Add($"---@field {function.Name} fun({string.Join(", ", parameters)}){(returns is null ? string.Empty : ": " + returns)} {Line(function.Summary)}");
            }
        }

        foreach (var (name, lines) in classes)
        {
            lua.Append(Inv, $"---@class {name}\n");
            foreach (var line in lines.Distinct(StringComparer.Ordinal))
            {
                lua.Append(line).Append('\n');
            }

            lua.Append('\n');
        }

        foreach (var global in ScriptApiCatalog.Globals.Where(g => !ScriptApiCatalog.IsBuiltinGlobal(g.Name)).OrderBy(g => g.Name, StringComparer.Ordinal))
        {
            var type = global.MemberTable ?? (global.Kind == ScriptApiKind.Function ? "function" : "any");
            lua.Append(Inv, $"---{Line(global.Summary)}\n---@type {type}\n{global.Name} = nil\n\n");
        }

        foreach (var member in ScriptApiCatalog.Lifecycle)
        {
            lua.Append(Inv, $"---{Line(member.Summary)}\n---{member.Signature}\n");
        }

        return lua.ToString();
    }

    // The member list a generated table's members join, as the catalog names it (a module named like a handwritten list of
    // values, Vector3, is "Vector3Library").
    private static string ListName(LuaApiTable table) =>
        table.Kind == LuaApiTableKind.Module && !table.Extends && ScriptApiCatalog.MemberTables.Contains(table.Name + "Library") ? table.Name + "Library" : table.Name;

    // "function(value, option)" -> "fun(value: any, option: any)".
    private static string LsCallback(string signature)
    {
        var open = signature.IndexOf('(', StringComparison.Ordinal);
        var names = open < 0 ? [] : signature[(open + 1)..].TrimEnd(')').Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return "fun(" + string.Join(", ", names.Select(n => n + ": any")) + ")";
    }

    // The model's names are LuaLS names already (X?, X[]); a Dim2 may also be given as four numbers.
    private static string LsType(string luaType) =>
        luaType is "Dim2" ? "Dim2|number[]" : luaType is "Dim2?" ? "(Dim2|number[])?" : luaType;

    private static string Line(string text) => text.Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);

    // ---- JSON ----

    public static string Json()
    {
        var model = LuaApiModel.Current;
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteString("generator", "Wisko.Engine.Scripting.Api.LuaApiDocs");
            json.WriteStartArray("tables");
            foreach (var table in model.Tables)
            {
                json.WriteStartObject();
                json.WriteString("name", table.Name);
                json.WriteString("kind", table.Kind.ToString());
                if (table.Kind == LuaApiTableKind.Extension)
                {
                    json.WriteString("class", table.ClrType.Name);
                }

                json.WriteString("summary", table.Summary);
                json.WriteString("implementation", table.Implementation.ToString());
                json.WriteString("since", table.Since);
                json.WriteStartArray("properties");
                foreach (var property in table.Properties)
                {
                    json.WriteStartObject();
                    json.WriteString("name", property.Name);
                    json.WriteString("type", property.LuaType);
                    json.WriteBoolean("readOnly", property.ReadOnly);
                    json.WriteString("summary", property.Summary);
                    if (property.Category.Length > 0)
                    {
                        json.WriteString("category", property.Category);
                    }

                    WriteRange(json, property.Min, property.Max);
                    if (property.Tweenable)
                    {
                        json.WriteBoolean("tweenable", true);
                    }

                    if (property.Deprecated is { } use)
                    {
                        json.WriteString("deprecated", use);
                    }

                    json.WriteEndObject();
                }

                json.WriteEndArray();
                json.WriteStartArray("functions");
                foreach (var function in table.Functions)
                {
                    json.WriteStartObject();
                    json.WriteString("name", function.Name);
                    json.WriteBoolean("method", function.IsMethod);
                    json.WriteString("signature", function.Signature);
                    json.WriteString("summary", function.Summary);
                    json.WriteStartArray("parameters");
                    foreach (var parameter in function.Parameters)
                    {
                        json.WriteStartObject();
                        json.WriteString("name", parameter.Name);
                        json.WriteString("type", parameter.LuaType);
                        json.WriteBoolean("optional", parameter.Optional);
                        if (parameter.DefaultText is { } text)
                        {
                            json.WriteString("default", text);
                        }

                        WriteRange(json, parameter.Min, parameter.Max);
                        if (parameter.MaxLength > 0)
                        {
                            json.WriteNumber("maxLength", parameter.MaxLength);
                        }

                        json.WriteEndObject();
                    }

                    json.WriteEndArray();
                    json.WriteStartArray("returns");
                    foreach (var type in function.ReturnTypes)
                    {
                        json.WriteStringValue(type);
                    }

                    json.WriteEndArray();
                    if (function.EventCallback is { } callback)
                    {
                        json.WriteString("eventCallback", callback);
                    }

                    if (function.Errors is { } errors)
                    {
                        json.WriteString("errors", errors);
                    }

                    if (function.Deprecated is { } replacement)
                    {
                        json.WriteString("deprecated", replacement);
                    }

                    json.WriteEndObject();
                }

                json.WriteEndArray();
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteStartArray("enums");
            foreach (var e in model.Enums)
            {
                json.WriteStartObject();
                json.WriteString("name", e.Name);
                json.WriteString("summary", e.Summary);
                json.WriteStartArray("values");
                foreach (var value in e.Values)
                {
                    json.WriteStringValue(value.Name);
                }

                json.WriteEndArray();
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteStartArray("structs");
            foreach (var s in model.Structs)
            {
                json.WriteStartObject();
                json.WriteString("name", s.Name);
                json.WriteString("summary", s.Summary);
                json.WriteStartArray("fields");
                foreach (var field in s.Fields)
                {
                    json.WriteStartObject();
                    json.WriteString("name", field.Name);
                    json.WriteString("type", field.LuaType);
                    WriteRange(json, field.Min, field.Max);
                    json.WriteEndObject();
                }

                json.WriteEndArray();
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteStartArray("handwritten");
            foreach (var listName in ScriptApiCatalog.MemberTables.OrderBy(n => n, StringComparer.Ordinal))
            {
                json.WriteStartObject();
                json.WriteString("name", listName);
                json.WriteStartArray("members");
                foreach (var member in ScriptApiCatalog.GetMembers(listName).OrderBy(m => m.Name, StringComparer.Ordinal))
                {
                    json.WriteStartObject();
                    json.WriteString("name", member.Name);
                    json.WriteString("kind", member.Kind.ToString());
                    json.WriteString("signature", member.Signature);
                    json.WriteEndObject();
                }

                json.WriteEndArray();
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
    }

    private static void WriteRange(Utf8JsonWriter json, double min, double max)
    {
        if (!double.IsNaN(min))
        {
            json.WriteNumber("min", min);
        }

        if (!double.IsNaN(max))
        {
            json.WriteNumber("max", max);
        }
    }

    /// <summary>Writes every file under <paramref name="docsFolder"/> (LF line endings); returns the paths written.</summary>
    public static IReadOnlyList<string> WriteAll(string docsFolder)
    {
        var written = new List<string>();
        foreach (var (path, generate) in Files)
        {
            var full = System.IO.Path.Combine(docsFolder, path.Replace('/', System.IO.Path.DirectorySeparatorChar));
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
            File.WriteAllText(full, generate(), new UTF8Encoding(false));
            written.Add(full);
        }

        return written;
    }
}
