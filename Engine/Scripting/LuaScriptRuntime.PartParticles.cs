using KeraLua;
using Wisko.Engine.Gameplay;
using LuaState = KeraLua.Lua;

namespace Wisko.Engine.Scripting;

// A Part's own particle effect in Play: object:AddParticles / RemoveParticles and object.Particles
// ("ptladd", "ptlremove", "ptlget"). The emitter is an ordinary ParticleEmitter (its id goes back to the gameplay
// prelude, which wraps it like Particles.CreateEmitter's) that follows its Part.
public sealed partial class LuaScriptRuntime
{
    private int HostPartParticles(LuaState lua, string request, World.Part part)
    {
        if (Gameplay is not { } session)
        {
            return Refuse(lua, "particles are not available here (no Play session)");
        }

        switch (request)
        {
            case "ptlget":
                lua.PushBoolean(true);
                if (session.PartEmitter(part) is { } current)
                {
                    lua.PushInteger(current.Id);
                }
                else
                {
                    lua.PushNil();
                }

                return 2;

            case "ptlremove":
                session.DetachPartEmitter(part);
                part.Particles = null;
                return Accept(lua);
        }

        var source = lua.Type(3) == LuaType.String ? (lua.ToString(3, false) ?? string.Empty).Trim().Replace('\\', '/') : string.Empty;
        ParticleEffect effect;
        string? asset = null;
        if (source.Length == 0)
        {
            effect = ParticleEffect.Default;
        }
        else if (ParticleEffect.Preset(source) is { } preset)
        {
            effect = preset;
        }
        else if (source.EndsWith(ParticleEffect.Extension, StringComparison.OrdinalIgnoreCase))
        {
            if (ResolveEffectAsset(source, out var problem) is not { } loaded)
            {
                return Refuse(lua, "AddParticles: " + problem);
            }

            effect = loaded;
            asset = source;
        }
        else
        {
            return Refuse(lua, $"AddParticles: \"{source}\" is neither a preset ({string.Join(", ", ParticleEffect.Presets.Select(p => p.Name))}) "
                + "nor an effect asset (\"Assets/Effects/Fire.particles.json\")");
        }

        var particles = new World.PartParticles { Effect = effect, EffectAsset = asset }.Sanitized();
        if (session.AttachPartEmitter(part, particles.Effect, enabled: true) is not { } emitter)
        {
            return Refuse(lua, $"AddParticles: there can be at most {ParticleSystem.MaxEmitters} particle emitters at once");
        }

        part.Particles = particles;
        lua.PushBoolean(true);
        lua.PushInteger(emitter.Id);
        return 2;
    }

    // An effect asset by project path: the editor's (unsaved edits included), else the saved file.
    private ParticleEffect? ResolveEffectAsset(string path, out string problem)
    {
        problem = string.Empty;
        if (path.Length > 260 || path.Contains("..", StringComparison.Ordinal) || Path.IsPathRooted(path) || path.Contains(':')
            || !path.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
        {
            problem = $"\"{path}\" is not a project effect path (e.g. \"Assets/Effects/Fire.particles.json\")";
            return null;
        }

        if (_options.ResolveEffect?.Invoke(path) is { } known)
        {
            return known;
        }

        if (_options.ProjectRoot is not { } root)
        {
            problem = "effect assets are not available here (no project)";
            return null;
        }

        var full = Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));
        try
        {
            if (!File.Exists(full) || new FileInfo(full).Length > Graphics.SharedAssetLibrary<ParticleEffect>.MaxFileBytes)
            {
                problem = $"there is no effect \"{path}\" in the project";
                return null;
            }

            var (effect, error) = ParticleEffect.Read(File.ReadAllText(full));
            problem = effect is null ? $"\"{path}\": {error}" : string.Empty;
            return effect;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            problem = $"\"{path}\" could not be read ({ex.Message})";
            return null;
        }
    }
}
