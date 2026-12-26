using KeraLua;
using Wisko.Engine.Audio;
using Wisko.Engine.Math;
using LuaState = KeraLua.Lua;

namespace Wisko.Engine.Scripting;

// Audio's host side, reached through hostView with "aud..." requests (the sandbox checked types and
// finite numbers). Answers true, values or false, message; never throws into Lua.
public sealed partial class LuaScriptRuntime
{
    private static readonly string[] SoundEffectKinds = ["LowPass", "HighPass", "Echo", "Reverb"];

    private int HostAudio(LuaState lua, string request, string key)
    {
        if (_options.Audio is not { } audio)
        {
            return Refuse(lua, "Audio is not available here (no Play session)");
        }

        var mixer = audio.Mixer;
        switch (request)
        {
            case "audplay":
            {
                // key = path; 3.. = volume, pitch, loop, bus, x, y, z, minDistance, maxDistance, pan, fadeIn, startTime
                var d = new AudioPlayOptions();
                var position = lua.Type(7) == LuaType.Number ? new Vector3((float)lua.ToNumber(7), (float)lua.ToNumber(8), (float)lua.ToNumber(9)) : (Vector3?)null;
                var options = new AudioPlayOptions
                {
                    Volume = (float)(NumberAt(lua, 3) ?? d.Volume),
                    Pitch = (float)(NumberAt(lua, 4) ?? d.Pitch),
                    Loop = lua.Type(5) == LuaType.Boolean && lua.ToBoolean(5),
                    Bus = lua.Type(6) == LuaType.String ? lua.ToString(6, false) ?? d.Bus : d.Bus,
                    Position = position,
                    MinDistance = (float)(NumberAt(lua, 10) ?? d.MinDistance),
                    MaxDistance = (float)(NumberAt(lua, 11) ?? d.MaxDistance),
                    Pan = (float)(NumberAt(lua, 12) ?? d.Pan),
                    FadeIn = (float)(NumberAt(lua, 13) ?? d.FadeIn),
                    StartTime = (float)(NumberAt(lua, 14) ?? d.StartTime)
                };
                if (!audio.TryPlay(key, options, out var id, out var error))
                {
                    return Refuse(lua, error ?? "the sound could not play");
                }

                lua.PushBoolean(true);
                lua.PushInteger(id);
                return 2;
            }

            case "audpreload":
                return audio.TryPreload(key, out var preloadError) ? Accept(lua) : Refuse(lua, preloadError ?? "the sound could not load");

            case "audstopall":
                mixer.StopAll();
                return Accept(lua);

            case "audstop":
                mixer.Stop((int)lua.ToNumber(3), (float)(NumberAt(lua, 4) ?? 0f));
                return Accept(lua);

            case "audpause":
                mixer.SetPaused((int)lua.ToNumber(3), lua.ToBoolean(4));
                return Accept(lua);

            case "audget":
            {
                var id = (int)lua.ToNumber(3);
                var options = mixer.OptionsOf(id);
                switch (key)
                {
                    case "IsPlaying":
                        lua.PushBoolean(true);
                        lua.PushBoolean(mixer.IsPlaying(id));
                        return 2;
                    case "Time":
                        lua.PushBoolean(true);
                        lua.PushNumber(mixer.TimeOf(id));
                        return 2;
                }

                if (options is null)
                {
                    // An ended sound keeps answering (IsPlaying false); its settings are gone.
                    return Refuse(lua, $"the sound has ended (Sound.{key} is only there while it plays)");
                }

                lua.PushBoolean(true);
                switch (key)
                {
                    case "Volume":
                        lua.PushNumber(options.Volume);
                        return 2;
                    case "Pitch":
                        lua.PushNumber(options.Pitch);
                        return 2;
                    case "Loop":
                        lua.PushBoolean(options.Loop);
                        return 2;
                    case "Pan":
                        lua.PushNumber(options.Pan);
                        return 2;
                    case "Bus":
                        lua.PushString(options.Bus);
                        return 2;
                    case "Length":
                        lua.PushNumber(mixer.LengthOf(id));
                        return 2;
                    case "Path":
                        lua.PushString(mixer.ClipNameOf(id) ?? string.Empty);
                        return 2;
                    case "Position" when options.Position is { } p:
                        lua.PushNumber(p.X);
                        lua.PushNumber(p.Y);
                        lua.PushNumber(p.Z);
                        return 4;
                    default:
                        lua.PushNil();
                        return 2;
                }
            }

            case "audset":
            {
                var id = (int)lua.ToNumber(3);
                if (!mixer.Exists(id))
                {
                    return Refuse(lua, $"the sound has ended (Sound.{key} cannot be changed)");
                }

                switch (key)
                {
                    case "Volume":
                        mixer.Update(id, o => o with { Volume = (float)lua.ToNumber(4) });
                        break;
                    case "Pitch":
                        mixer.Update(id, o => o with { Pitch = (float)lua.ToNumber(4) });
                        break;
                    case "Pan":
                        mixer.Update(id, o => o with { Pan = (float)lua.ToNumber(4) });
                        break;
                    case "Loop":
                        mixer.Update(id, o => o with { Loop = lua.ToBoolean(4) });
                        break;
                    case "Time":
                        mixer.Seek(id, lua.ToNumber(4));
                        break;
                    case "Position":
                        var position = lua.Type(4) == LuaType.Number ? new Vector3((float)lua.ToNumber(4), (float)lua.ToNumber(5), (float)lua.ToNumber(6)) : (Vector3?)null;
                        mixer.Update(id, o => o with { Position = position });
                        break;
                }

                return Accept(lua);
            }

            case "audbus":
            {
                var operation = lua.ToString(3, false);
                if (operation == "create")
                {
                    return mixer.TryCreateBus(key, out var createError) ? Accept(lua) : Refuse(lua, createError ?? "the bus could not be made");
                }

                if (mixer.Bus(key) is not { } bus)
                {
                    return Refuse(lua, $"no audio bus \"{key}\" (buses: {string.Join(", ", mixer.BusNames)})");
                }

                switch (operation)
                {
                    case "volume":
                        mixer.SetBusVolume(bus.Name, (float)lua.ToNumber(4));
                        return Accept(lua);
                    case "mute":
                        mixer.SetBusMuted(bus.Name, lua.ToBoolean(4));
                        return Accept(lua);
                    default:
                        lua.PushBoolean(true);
                        lua.PushNumber(bus.Volume);
                        return 2;
                }
            }

            case "audeffect":
            {
                if (mixer.Bus(key) is not { } bus)
                {
                    return Refuse(lua, $"no audio bus \"{key}\" (buses: {string.Join(", ", mixer.BusNames)})");
                }

                var kind = SoundEffectKinds.FirstOrDefault(k => string.Equals(k, lua.ToString(3, false), StringComparison.OrdinalIgnoreCase));
                if (kind is null)
                {
                    return Refuse(lua, $"no audio effect \"{lua.ToString(3, false)}\" (effects: {string.Join(", ", SoundEffectKinds)})");
                }

                if (!lua.ToBoolean(4))
                {
                    mixer.SetBusEffect(bus.Name, kind, null);
                    return Accept(lua);
                }

                var a = NumberAt(lua, 5);
                var b = NumberAt(lua, 6);
                var c = NumberAt(lua, 7);
                IAudioEffect effect = kind switch
                {
                    "LowPass" => new FilterEffect(false, (float)(a ?? 1000d)),
                    "HighPass" => new FilterEffect(true, (float)(a ?? 500d)),
                    "Echo" => new EchoEffect { Delay = (float)(a ?? 0.3d), Feedback = (float)(b ?? 0.35d), Mix = (float)(c ?? 0.35d) },
                    _ => new ReverbEffect { Room = (float)(a ?? 0.5d), Damping = (float)(b ?? 0.4d), Mix = (float)(c ?? 0.25d) }
                };
                mixer.SetBusEffect(bus.Name, kind, effect);
                return Accept(lua);
            }

            case "audbuses":
                PushNameList(lua, mixer.BusNames);
                return 2;

            case "audsounds":
                PushNameList(lua, AudioEngine.ProjectSounds(audio.ProjectRoot));
                return 2;

            default:
                return Refuse(lua, $"unknown audio request {request}");
        }
    }

    // object.Sound's host side (hostScene "snd...", the object at 2, the key or path at 3, a value at 4).
    private int HostPartSound(LuaState lua, string request, World.Part part, string key)
    {
        var audio = _options.Audio;
        switch (request)
        {
            case "sndhas":
                lua.PushBoolean(true);
                lua.PushBoolean(part.Sound is not null);
                return 2;
            case "sndadd":
                if (audio is not null && !audio.TryPreload(key, out var addError))
                {
                    return Refuse(lua, addError ?? "the sound could not load");
                }

                if (audio is null && !key.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                {
                    return Refuse(lua, $"\"{key}\": Wisko plays WAV files (.wav)");
                }

                audio?.StopEmitter(part, 0f);
                part.Sound = new World.PartSound { Clip = key, PlayOnStart = false }.Sanitized();
                return Accept(lua);
            case "sndremove":
                audio?.StopEmitter(part, 0f);
                part.Sound = null;
                return Accept(lua);
        }

        if (part.Sound is not { } sound)
        {
            return Refuse(lua, $"'{part.Name}' has no sound (AddSound gives it one)");
        }

        switch (request)
        {
            case "sndplay":
                if (audio is null)
                {
                    return Refuse(lua, "Audio is not available here (no Play session)");
                }

                return audio.PlayEmitter(part, out var playError) ? Accept(lua) : Refuse(lua, playError ?? "the sound could not play");
            case "sndstop":
                audio?.StopEmitter(part, (float)(NumberAt(lua, 4) ?? 0d));
                return Accept(lua);
            case "sndpause" or "sndresume":
                audio?.SetEmitterPaused(part, request == "sndpause");
                return Accept(lua);
            case "sndget":
                lua.PushBoolean(true);
                switch (key)
                {
                    case "Clip": lua.PushString(sound.Clip); break;
                    case "Volume": lua.PushNumber(sound.Volume); break;
                    case "Pitch": lua.PushNumber(sound.Pitch); break;
                    case "Loop": lua.PushBoolean(sound.Loop); break;
                    case "PlayOnStart": lua.PushBoolean(sound.PlayOnStart); break;
                    case "Spatial": lua.PushBoolean(sound.Spatial); break;
                    case "MinDistance": lua.PushNumber(sound.MinDistance); break;
                    case "MaxDistance": lua.PushNumber(sound.MaxDistance); break;
                    case "Bus": lua.PushString(sound.Bus); break;
                    case "IsPlaying": lua.PushBoolean(audio?.EmitterPlaying(part) == true); break;
                    default: lua.PushNil(); break;
                }

                return 2;
            default:
            {
                // sndset
                string? problem = null;
                var next = key switch
                {
                    "Clip" when lua.Type(4) == LuaType.String => sound with { Clip = lua.ToString(4, false) ?? sound.Clip },
                    "Volume" or "Pitch" or "MinDistance" or "MaxDistance" when lua.Type(4) == LuaType.Number => key switch
                    {
                        "Volume" => sound with { Volume = (float)lua.ToNumber(4) },
                        "Pitch" => sound with { Pitch = (float)lua.ToNumber(4) },
                        "MinDistance" => sound with { MinDistance = (float)lua.ToNumber(4) },
                        _ => sound with { MaxDistance = (float)lua.ToNumber(4) }
                    },
                    "Loop" or "PlayOnStart" or "Spatial" when lua.Type(4) == LuaType.Boolean => key switch
                    {
                        "Loop" => sound with { Loop = lua.ToBoolean(4) },
                        "PlayOnStart" => sound with { PlayOnStart = lua.ToBoolean(4) },
                        _ => sound with { Spatial = lua.ToBoolean(4) }
                    },
                    "Bus" when lua.Type(4) == LuaType.String => World.PartSound.BusChoices.Any(b => string.Equals(b, lua.ToString(4, false), StringComparison.OrdinalIgnoreCase))
                        ? sound with { Bus = lua.ToString(4, false)! }
                        : null,
                    _ => null
                };
                if (next is null)
                {
                    problem = key switch
                    {
                        "Clip" => "PartSound.Clip must be a sound path (a string)",
                        "Bus" => $"PartSound.Bus must be one of {string.Join(", ", World.PartSound.BusChoices)}",
                        "Loop" or "PlayOnStart" or "Spatial" => $"PartSound.{key} must be true or false",
                        _ => $"PartSound.{key} must be a number"
                    };
                    return Refuse(lua, problem);
                }

                if (key == "Clip" && audio is not null && !audio.TryPreload(next.Clip, out var clipError))
                {
                    return Refuse(lua, clipError ?? "the sound could not load");
                }

                part.Sound = next.Sanitized();
                if (key == "Clip" && audio?.EmitterPlaying(part) == true)
                {
                    audio.PlayEmitter(part, out _); // a new clip: it starts over with it
                }
                else
                {
                    audio?.RefreshEmitter(part);
                }

                return Accept(lua);
            }
        }
    }

    // object.Sprite's host side: hostScene "spr...", the object at 2, the key at 3, a value at 4.
    private static int HostSprite(LuaState lua, string request, World.Part part, string key)
    {
        switch (request)
        {
            case "sprhas":
                lua.PushBoolean(true);
                lua.PushBoolean(part.Sprite is not null);
                return 2;
            case "spradd":
                part.Sprite ??= new World.PartSprite();
                return Accept(lua);
            case "sprremove":
                part.Sprite = null;
                return Accept(lua);
        }

        if (part.Sprite is not { } s)
        {
            return Refuse(lua, $"'{part.Name}' is not a sprite (AddSprite makes it one)");
        }

        if (request == "sprget")
        {
            lua.PushBoolean(true);
            switch (key)
            {
                case "Texture": if (s.Texture is null) { lua.PushNil(); } else { lua.PushString(s.Texture); } break;
                case "Columns": lua.PushInteger(s.Columns); break;
                case "Rows": lua.PushInteger(s.Rows); break;
                case "Frame": lua.PushInteger(s.Frame); break;
                case "LastFrame": lua.PushInteger(s.LastFrame); break;
                case "Fps": lua.PushNumber(s.Fps); break;
                case "Loop": lua.PushBoolean(s.Loop); break;
                case "Facing": lua.PushString(s.Facing.ToString()); break;
                case "Opacity": lua.PushNumber(s.Opacity); break;
                case "Additive": lua.PushBoolean(s.Additive); break;
                case "Lit": lua.PushBoolean(s.Lit); break;
                case "Text": if (s.Text is null) { lua.PushNil(); } else { lua.PushString(s.Text); } break;
                case "TextBackground": lua.PushBoolean(s.TextBackground); break;
                default: lua.PushNil(); break;
            }

            return 2;
        }

        // sprset
        var type = lua.Type(4);
        World.PartSprite? next = key switch
        {
            "Texture" when type == LuaType.Nil => s with { Texture = null },
            "Texture" when type == LuaType.String && ParticleTextureProblem(lua.ToString(4, false) ?? string.Empty) is null => s with { Texture = lua.ToString(4, false) },
            "Text" when type == LuaType.Nil => s with { Text = null },
            "Text" when type == LuaType.String => s with { Text = lua.ToString(4, false) },
            "Columns" when type == LuaType.Number => s with { Columns = (int)lua.ToNumber(4) },
            "Rows" when type == LuaType.Number => s with { Rows = (int)lua.ToNumber(4) },
            "Frame" when type == LuaType.Number => s with { Frame = (int)lua.ToNumber(4) },
            "LastFrame" when type == LuaType.Number => s with { LastFrame = (int)lua.ToNumber(4) },
            "Fps" when type == LuaType.Number => s with { Fps = (float)lua.ToNumber(4) },
            "Opacity" when type == LuaType.Number => s with { Opacity = (float)lua.ToNumber(4) },
            "Loop" when type == LuaType.Boolean => s with { Loop = lua.ToBoolean(4) },
            "Additive" when type == LuaType.Boolean => s with { Additive = lua.ToBoolean(4) },
            "Lit" when type == LuaType.Boolean => s with { Lit = lua.ToBoolean(4) },
            "TextBackground" when type == LuaType.Boolean => s with { TextBackground = lua.ToBoolean(4) },
            "Facing" when type == LuaType.String && Enum.TryParse<World.SpriteFacing>(lua.ToString(4, false), ignoreCase: true, out var facing)
                && Enum.IsDefined(facing) && !int.TryParse(lua.ToString(4, false), out _) => s with { Facing = facing },
            _ => null
        };
        if (next is null)
        {
            return Refuse(lua, key switch
            {
                "Texture" => "Sprite.Texture must be a project image path (\"Assets/Textures/tree.png\") or nil",
                "Text" => "Sprite.Text must be a string or nil",
                "Facing" => "Sprite.Facing must be \"Billboard\", \"Upright\" or \"Fixed\"",
                "Loop" or "Additive" or "Lit" or "TextBackground" => $"Sprite.{key} must be true or false",
                _ => $"Sprite.{key} must be a number"
            });
        }

        part.Sprite = next.Sanitized();
        return Accept(lua);
    }

    // Decals. object side: hostScene "dec...", the object at 2, the decal's values from 3:
    // position 3-5, normal 6-8, width 9, height 10, depth 11, rotation 12, texture 13, colour 14, opacity 15.
    private static int HostDecal(LuaState lua, string request, World.Part part)
    {
        switch (request)
        {
            case "deccount":
                lua.PushBoolean(true);
                lua.PushInteger(part.Decals?.Count ?? 0);
                return 2;
            case "decclear":
                part.Decals = null;
                return Accept(lua);
        }

        if (DecalArguments(lua, 3, out var args) is { } problem)
        {
            return Refuse(lua, problem);
        }

        var decal = Wisko.Engine.Graphics.Decals.Add(part, args.Point, args.Normal, args.Width, args.Height, args.Depth, args.Rotation,
            args.Texture, args.Color, args.Opacity, args.Roughness, args.Metallic);
        lua.PushBoolean(true);
        lua.PushBoolean(decal is not null);
        return 2;
    }

    // Decals.Spawn: the nearest scene object surface under the point (a ray from just above it, back along the normal,
    // as deep as the decal); true, its Id (nil when nothing is there).
    private int DecalSpawn(LuaState lua)
    {
        if (DecalArguments(lua, 3, out var args) is { } problem)
        {
            return Refuse(lua, problem);
        }

        var normal = args.Normal.Length > 1e-6f ? args.Normal.Normalized() : new Vector3(0f, 1f, 0f);
        var reach = MathF.Max(args.Depth, 0.05f);
        var origin = args.Point + normal * reach;
        var nearest = float.MaxValue;
        var hitIndex = -1;
        World.Part? hitPart = null;
        Vector3 hitPoint = default, hitNormal = default;
        for (var i = 0; i < _objects.Count; i++)
        {
            if (_objects[i] is not { Exists: true } obj || obj is not IScriptGraphicsTarget { Part: var part } || !part.Visible)
            {
                continue;
            }

            if (Wisko.Engine.Graphics.Decals.TryRaycast(part, origin, normal * -1f, reach * 2f, out var distance, out var point, out var surfaceNormal)
                && distance < nearest)
            {
                nearest = distance;
                hitIndex = i;
                hitPart = part;
                hitPoint = point;
                hitNormal = surfaceNormal;
            }
        }

        lua.PushBoolean(true);
        if (hitPart is null || Wisko.Engine.Graphics.Decals.Add(hitPart, hitPoint, hitNormal, args.Width, args.Height, args.Depth, args.Rotation,
                args.Texture, args.Color, args.Opacity, args.Roughness, args.Metallic) is null)
        {
            lua.PushNil();
            return 2;
        }

        lua.PushInteger(hitIndex + 1);
        return 2;
    }

    private readonly record struct DecalArgs(Vector3 Point, Vector3 Normal, float Width, float Height, float Depth, float Rotation, string? Texture,
        Vector3 Color, float Opacity, float Roughness = 0.8f, float Metallic = 0f);

    private static string? DecalArguments(LuaState lua, int at, out DecalArgs args)
    {
        args = default;
        var point = new Vector3((float)lua.ToNumber(at), (float)lua.ToNumber(at + 1), (float)lua.ToNumber(at + 2));
        var normal = new Vector3((float)lua.ToNumber(at + 3), (float)lua.ToNumber(at + 4), (float)lua.ToNumber(at + 5));
        var width = (float)lua.ToNumber(at + 6);
        var height = (float)lua.ToNumber(at + 7);
        var depth = (float)lua.ToNumber(at + 8);
        var rotation = (float)lua.ToNumber(at + 9);
        string? texture = lua.Type(at + 10) == LuaType.String ? lua.ToString(at + 10, false) : null;
        if (normal.Length < 1e-6f)
        {
            return "a decal's normal must not be zero";
        }

        if (width is <= 0f or > 1000f || height is <= 0f or > 1000f || depth is <= 0f or > 1000f)
        {
            return "a decal's Width, Height (or Size) and Depth must be from 0 to 1000 studs";
        }

        if (texture is not null && ParticleTextureProblem(texture) is { } textureProblem)
        {
            return textureProblem.Replace("particle textures", "decal textures", StringComparison.Ordinal);
        }

        var color = new Vector3(1f, 1f, 1f);
        if (lua.Type(at + 11) == LuaType.String)
        {
            if (!ScriptObjectAccess.TryParseHex(lua.ToString(at + 11, false) ?? string.Empty, out color))
            {
                return "a decal's Color must be \"#RRGGBB\"";
            }
        }

        var roughness = lua.Type(at + 13) == LuaType.Number ? (float)global::System.Math.Clamp(lua.ToNumber(at + 13), 0d, 1d) : 0.8f;
        var metallic = lua.Type(at + 14) == LuaType.Number ? (float)global::System.Math.Clamp(lua.ToNumber(at + 14), 0d, 1d) : 0f;
        args = new DecalArgs(point, normal, width, height, depth, rotation, texture, color, (float)global::System.Math.Clamp(lua.ToNumber(at + 12), 0d, 1d),
            roughness, metallic);
        return null;
    }

    // object.ReflectionProbe's host side.
    private static int HostProbe(LuaState lua, string request, World.Part part, string key)
    {
        switch (request)
        {
            case "probehas":
                lua.PushBoolean(true);
                lua.PushBoolean(part.ReflectionProbe is not null);
                return 2;
            case "probeadd":
                part.ReflectionProbe ??= new World.PartReflectionProbe();
                return Accept(lua);
            case "proberemove":
                part.ReflectionProbe = null;
                return Accept(lua);
        }

        if (part.ReflectionProbe is not { } probe)
        {
            return Refuse(lua, $"'{part.Name}' is not a reflection probe (AddReflectionProbe makes it one)");
        }

        if (request == "probeget")
        {
            lua.PushBoolean(true);
            switch (key)
            {
                case "Resolution": lua.PushInteger(probe.Resolution); break;
                case "Realtime": lua.PushBoolean(probe.Realtime); break;
                case "Intensity": lua.PushNumber(probe.Intensity); break;
                default: lua.PushNil(); break;
            }

            return 2;
        }

        var type = lua.Type(4);
        World.PartReflectionProbe? next = key switch
        {
            "Resolution" when type == LuaType.Number && World.PartReflectionProbe.Resolutions.Contains((int)lua.ToNumber(4)) => probe with { Resolution = (int)lua.ToNumber(4) },
            "Realtime" when type == LuaType.Boolean => probe with { Realtime = lua.ToBoolean(4) },
            "Intensity" when type == LuaType.Number && double.IsFinite(lua.ToNumber(4)) => probe with { Intensity = (float)lua.ToNumber(4) },
            _ => null
        };
        if (next is null)
        {
            return Refuse(lua, key switch
            {
                "Resolution" => "ReflectionProbe.Resolution must be 64, 128 or 256",
                "Realtime" => "ReflectionProbe.Realtime must be true or false",
                _ => "ReflectionProbe.Intensity must be a number (0 to 2)"
            });
        }

        part.ReflectionProbe = next.Sanitized();
        return Accept(lua);
    }

    private static double? NumberAt(LuaState lua, int index) => lua.Type(index) == LuaType.Number ? lua.ToNumber(index) : null;

    private static int Accept(LuaState lua)
    {
        lua.PushBoolean(true);
        return 1;
    }

    // true, { names } for the sandbox.
    private static void PushNameList(LuaState lua, IReadOnlyList<string> names)
    {
        lua.PushBoolean(true);
        PushNames(lua, names);
    }
}
