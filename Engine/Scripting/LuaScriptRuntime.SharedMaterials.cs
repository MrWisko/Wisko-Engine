using KeraLua;
using Wisko.Engine.Graphics;
using LuaState = KeraLua.Lua;

namespace Wisko.Engine.Scripting;

// Shared materials in Play: Materials.Names() / Materials.Get(name) ("shmnames", "shmget") and
// object:GetSharedMaterial(slot?) / object:SetSharedMaterial(name, slot?) ("shmof", "shmset"). A material set in Play
// is the object's until Stop, like any other material change; the shared asset itself never changes from a script.
public sealed partial class LuaScriptRuntime
{
    private IReadOnlyList<(string Path, SurfaceMaterial Material)>? _sharedFromDisk;

    private IReadOnlyList<(string Path, SurfaceMaterial Material)> SharedMaterialList()
    {
        if (_options.SharedMaterials is { } source)
        {
            return source();
        }

        if (_sharedFromDisk is null)
        {
            var library = SharedMaterials.CreateLibrary();
            library.Load(_options.ProjectRoot);
            _sharedFromDisk = [.. library.Paths.Select(p => (p, library.Get(p)!))];
        }

        return _sharedFromDisk;
    }

    private static string SharedName(string path)
    {
        var file = path[(path.LastIndexOf('/') + 1)..];
        return file.EndsWith(SharedMaterials.Extension, StringComparison.OrdinalIgnoreCase) ? file[..^SharedMaterials.Extension.Length] : file;
    }

    private (string Path, SurfaceMaterial Material)? FindShared(string name)
    {
        foreach (var entry in SharedMaterialList())
        {
            if (string.Equals(SharedName(entry.Path), name, StringComparison.OrdinalIgnoreCase)
                || string.Equals(entry.Path, name, StringComparison.OrdinalIgnoreCase))
            {
                return entry;
            }
        }

        return null;
    }

    // Global: shmnames -> true, { names }; shmget (name) -> true, { values } or nil.
    private int HostSharedMaterialsGlobal(LuaState lua, string request)
    {
        if (request == "shmnames")
        {
            PushNameList(lua, [.. SharedMaterialList().Select(e => SharedName(e.Path))]);
            return 2;
        }

        var name = lua.Type(2) == LuaType.String ? lua.ToString(2, false) ?? string.Empty : string.Empty;
        lua.PushBoolean(true);
        if (FindShared(name) is not { } found)
        {
            lua.PushNil();
            return 2;
        }

        // A snapshot of its values, with the keys object.Material uses (a primitive showing it answers them).
        var probe = new World.Part("shared", Wisko.Engine.Math.Vector3.Zero, new Wisko.Engine.Math.Vector3(1f, 1f, 1f), found.Material.BaseColor)
        {
            Material = found.Material
        };
        lua.NewTable();
        lua.PushString("Name");
        lua.PushString(SharedName(found.Path));
        lua.SetTable(-3);
        lua.PushString("Path");
        lua.PushString(found.Path);
        lua.SetTable(-3);
        foreach (var key in ScriptGraphics.MaterialKeys)
        {
            var value = ScriptGraphics.GetMaterial(probe, key, null, out var error);
            if (error is null && value is not null)
            {
                lua.PushString(key);
                PushValue(lua, value);
                lua.SetTable(-3);
            }
        }

        return 2;
    }

    // Object: shmof (slot) -> true, name or nil; shmset (name or "", slot) -> true.
    private int HostSharedMaterialOf(LuaState lua, string request, World.Part part, string name)
    {
        var slot = SlotArgument(lua, 4, part) ?? 0;
        var index = part.Model is null ? 0 : slot;
        if (request == "shmof")
        {
            lua.PushBoolean(true);
            if (SharedMaterials.LinkAt(part, index) is { } linked)
            {
                lua.PushString(SharedName(linked));
            }
            else
            {
                lua.PushNil();
            }

            return 2;
        }

        if (name.Length == 0)
        {
            part.MaterialLinks = SharedMaterials.WithLink(part.MaterialLinks, index, null);
            return Accept(lua);
        }

        if (FindShared(name) is not { } found)
        {
            var known = SharedMaterialList().Select(e => SharedName(e.Path)).ToList();
            return Refuse(lua, $"SetSharedMaterial: there is no shared material \"{name}\""
                + (known.Count == 0 ? " (the project has none: Materials tab > Save as Shared Material)" : $" ({string.Join(", ", known)})"));
        }

        part.MaterialLinks = SharedMaterials.WithLink(part.MaterialLinks, index, found.Path);
        SharedMaterials.SetMaterialAt(part, index, found.Material);
        return Accept(lua);
    }
}
