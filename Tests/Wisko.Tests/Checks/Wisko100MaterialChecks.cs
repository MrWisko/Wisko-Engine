using Wisko.Engine.Assets;
using Wisko.Engine.Assets.Importing;
using Wisko.Engine.Editor;
using Wisko.Engine.Graphics;
using Wisko.Engine.Math;
using Wisko.Engine.Scripting;
using Wisko.Engine.World;
using static Wisko.Tests.TestSupport;

namespace Wisko.Tests.Checks;

/// <summary>
/// Wisko 1.0.0, M7 materials: the texture offset (data, sanitising, save and load with older files unchanged, the
/// Materials tab's Offset rows) and per-slot materials from Lua (MaterialCount, GetMaterialNames, GetMaterial by number
/// or name, a slot's edits and Reset touching that slot only, object.Material still changing every slot, refusals).
/// </summary>
internal static class Wisko100MaterialChecks
{
    public static void Data(TestReport report)
    {
        var d = SurfaceMaterial.Default;
        report.Check("M7 offset: the default material has no offset", d.UvOffsetX == 0f && d.UvOffsetY == 0f);
        var clamped = (d with { UvOffsetX = 1e9f, UvOffsetY = float.NaN }).Sanitized();
        report.Check("M7 offset: sanitising clamps huge offsets and replaces non-finite ones",
            clamped.UvOffsetX == 10000f && clamped.UvOffsetY == 0f, $"{clamped.UvOffsetX} {clamped.UvOffsetY}");

        var dto = GraphicsDto.ToDto(d with { UvOffsetX = 0.25f, UvOffsetY = -1.5f });
        var back = GraphicsDto.FromDto(dto);
        report.Check("M7 offset: saved as UvOffset [x, y] and read back", dto?.UvOffset is [0.25f, -1.5f]
            && back is { UvOffsetX: 0.25f, UvOffsetY: -1.5f });
        var plain = GraphicsDto.ToDto(d with { Metallic = 1f });
        report.Check("M7 offset: a material without an offset writes no UvOffset key (older files stay byte-identical)",
            plain is { UvOffset: null });
        var json = System.Text.Json.JsonSerializer.Serialize(plain, new System.Text.Json.JsonSerializerOptions
        {
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull // as SceneFile writes
        });
        report.Check("M7 offset: the key is absent from the JSON of an unchanged material", !json.Contains("UvOffset", StringComparison.Ordinal), json);
        var older = GraphicsDto.FromDto(new SurfaceMaterialDto { Metallic = 1f, UvScale = [2f, 2f] });
        report.Check("M7 offset: a material saved before 1.0.0 (no UvOffset) loads with offset 0", older is { UvOffsetX: 0f, UvOffsetY: 0f, UvScaleX: 2f });

        var target = new MaterialSheetTarget("Box", false, d with { UvOffsetX = 0.5f }, new Vector3(1f, 1f, 1f), [], 0, false, null, false);
        var rows = MaterialSheet.Rows(target, null, universal: true, readOnly: false);
        var offsetRow = rows.FirstOrDefault(r => r.Key == "m.uvOffsetX");
        report.Check("M7 editor: the Materials tab has Offset X and Offset Y rows after Tiling",
            offsetRow is not null && rows.Any(r => r.Key == "m.uvOffsetY")
            && rows.FindIndex(r => r.Key == "m.uvOffsetX") > rows.FindIndex(r => r.Key == "m.uvScaleY"), offsetRow?.Value);
        var slid = MaterialSheet.Slide(d, "m.uvOffsetX", 0.75f);
        report.Check("M7 editor: dragging Offset X to 3/4 gives +0.5 (range -1 to 1, steps of 0.01)", MathF.Abs(slid.UvOffsetX - 0.5f) < 1e-6f, $"{slid.UvOffsetX}");
    }

    private const string Probe = """
        function Start()
          local box = Scene.Find("Box")
          chk("primitive_one_slot", box.MaterialCount == 1 and #box:GetMaterialNames() == 1 and box:GetMaterialNames()[1] == "Material 1")
          local only = box:GetMaterial(1)
          chk("primitive_slot_is_material", only.Slot == 1 and box.Material.Slot == nil)
          only.Metallic = 1
          chk("primitive_slot_writes_material", box.Material.Metallic == 1)
          chk("slot_out_of_range_refused", not pcall(function() return box:GetMaterial(2) end))
          local okZero, zeroError = pcall(function() return box:GetMaterial(0) end)
          chk("slot_zero_named", not okZero and string.find(zeroError, "slots 1 to 1", 1, true) ~= nil)
          chk("slot_fraction_refused", not pcall(function() return box:GetMaterial(1.5) end))
          chk("slot_type_refused", not pcall(function() return box:GetMaterial(true) end))
          chk("slot_needs_colon", not pcall(function() return box.GetMaterial(1) end))
          chk("materialcount_read_only", not pcall(function() box.MaterialCount = 3 end))
          chk("slot_read_only", not pcall(function() only.Slot = 2 end))

          only.UvOffsetX = 0.25
          only.UvOffsetY = -2
          chk("offset_values", only.UvOffsetX == 0.25 and only.UvOffsetY == -2)
          chk("offset_range_refused", not pcall(function() only.UvOffsetX = 20000 end))
          chk("offset_nan_refused", not pcall(function() only.UvOffsetX = 0 / 0 end))

          local bottle = Scene.Find("Bottle")
          local names = bottle:GetMaterialNames()
          chk("model_slots", bottle.MaterialCount == #names and #names >= 2)
          local second = bottle:GetMaterial(2)
          chk("slot_view_cached", rawequal(second, bottle:GetMaterial(2)) and rawequal(second, bottle:GetMaterial(names[2])))
          chk("slot_by_name", bottle:GetMaterial(names[2]).Slot == 2 and bottle:GetMaterial(string.upper(names[2])).Slot == 2)
          local okName, nameError = pcall(function() return bottle:GetMaterial("Nope") end)
          chk("slot_unknown_name_lists_names", not okName and string.find(nameError, names[1], 1, true) ~= nil)
          chk("slot_tostring", string.find(tostring(second), "slot 2", 1, true) ~= nil)

          local first = bottle:GetMaterial(1)
          local firstRoughness, firstMetallic, firstTint = first.Roughness, first.Metallic, first.Tint
          second.Roughness = 0.123
          second.Tint = "#FF0000"
          chk("slot_write_only_that_slot", math.abs(second.Roughness - 0.123) < 1e-6 and math.abs(bottle:GetMaterial(1).Roughness - firstRoughness) < 1e-6
            and second.Tint == "#FF0000")
          second:ApplyPreset("Metal")
          chk("slot_preset_only_that_slot", second.Preset == "Metal" and second.Metallic == 1 and first.Metallic == firstMetallic
            and math.abs(first.Roughness - firstRoughness) < 1e-6 and first.Tint == firstTint)
          second:Reset()
          chk("slot_reset_only_that_slot", second.Tint ~= "#FF0000")

          bottle.Material.Roughness = 0.9
          chk("material_writes_every_slot", math.abs(bottle:GetMaterial(1).Roughness - 0.9) < 1e-6 and math.abs(bottle:GetMaterial(2).Roughness - 0.9) < 1e-6)
          bottle:GetMaterial(2).UvOffsetY = 0.5
          chk("model_slot_offset", bottle:GetMaterial(2).UvOffsetY == 0.5 and bottle:GetMaterial(1).UvOffsetY == 0)
        end
        """;

    private static readonly string[] Expected =
    [
        "primitive_one_slot", "primitive_slot_is_material", "primitive_slot_writes_material", "slot_out_of_range_refused", "slot_zero_named",
        "slot_fraction_refused", "slot_type_refused", "slot_needs_colon", "materialcount_read_only", "slot_read_only", "offset_values",
        "offset_range_refused", "offset_nan_refused", "model_slots", "slot_view_cached", "slot_by_name", "slot_unknown_name_lists_names",
        "slot_tostring", "slot_write_only_that_slot", "slot_preset_only_that_slot", "slot_reset_only_that_slot", "material_writes_every_slot",
        "model_slot_offset"
    ];

    public static void Lua(TestReport report, string dir)
    {
        var root = GameplayV5Checks.Project(dir, ("ProbeSlots", Probe));
        var workspace = new Workspace();
        var box = GameplayV5Checks.Add(workspace, "Box", new Vector3(0f, 2f, 0f), new Vector3(4f, 4f, 4f), true);
        using var importer = new AssimpModelImporter();
        var asset = new ModelAsset("Assets/Models/WaterBottle/WaterBottle.glb", importer.Import(GraphicsDemo.ModelFile("WaterBottle")));
        var bottle = GraphicsDemo.ModelPart("Bottle", asset, new Vector3(8f, 0f, 0f), 10f);
        workspace.AddPart(bottle);
        GameplayV5Checks.AddProbe(workspace, "ProbeSlots");
        var session = GameplayV5Checks.Begin(root, workspace, graphics: GraphicsSettings.Default);
        GameplayV5Checks.Run(session, 3);
        AssertLuaChecks(report, "M7 Lua slots", session.Log, Expected);
        AssertNoFaults(report, "M7 Lua slots", session.Faults);
        var during = bottle.ModelMaterials;
        report.Check("M7 Lua slots: while playing, slot 2 carries its own offset and slot 1 none",
            during?.Get(1) is { UvOffsetY: 0.5f } && during.Get(0) is { UvOffsetY: 0f }, $"{during?.Count} overrides");
        report.Check("M7 Lua slots: while playing, the box has its offset", box.Material is { UvOffsetX: 0.25f, UvOffsetY: -2f, Metallic: 1f });
        GameplayV5Checks.End(session, workspace);
        report.Check("M7 Lua slots: Stop brings both back (no material, no model overrides)", box.Material is null && bottle.ModelMaterials is null);

        // Host side, directly: names follow the editor's rule and slots resolve by number or name.
        var names = ScriptGraphics.SlotNames(bottle);
        report.Check("M7 slots: the names are the model's materials (unnamed ones 'Material N'), as the editor lists them",
            names.Count == asset.Model.Materials.Count && names.All(n => n.Length > 0), string.Join(", ", names));
        var missing = ScriptGraphics.ResolveSlot(bottle, 99.0, out var error);
        report.Check("M7 slots: 1-based numbers and names resolve to 0-based slots",
            ScriptGraphics.ResolveSlot(bottle, 2.0, out _) == 1 && ScriptGraphics.ResolveSlot(bottle, names[0], out _) == 0
            && missing is null && error is not null, error);
    }
}
