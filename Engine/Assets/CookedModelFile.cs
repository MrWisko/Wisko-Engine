using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Wisko.Engine.Assets.Importing;
using Wisko.Engine.Math;
using Quaternion = System.Numerics.Quaternion;

namespace Wisko.Engine.Assets;

/// <summary>
/// A decoded model saved as Wisko's own binary file: an exported game loads its models from these
/// instead of decoding the original files with Assimp, so it needs no Assimp and no Microsoft Visual C++ runtime, and
/// starts faster. The file holds exactly the <see cref="ImportedModel"/> the editor decodes (meshes, materials, embedded
/// images, nodes, skins and animation clips); <see cref="Equivalent"/> proves a written file reads back equal, and the
/// exporter checks every model it writes that way.
/// <para>Layout: the ASCII magic "WISKOMDL", a format version (int32), a compression byte (0 none, 1 Deflate), then the
/// body. Little-endian, as written by <see cref="BinaryWriter"/> on x64. Arrays of plain values (positions, indices,
/// weights, keyframes) are stored as their raw bytes. Nothing in the file depends on the machine or the time it was
/// written: the same model gives the same bytes. External texture paths are stored relative to the project folder (a
/// path outside the project is not stored: that texture then reads as missing, as it would on another computer).</para>
/// </summary>
public static class CookedModelFile
{
    public const string Extension = ".wiskomodel";

    /// <summary>The folder, inside an exported game's project folder, that holds the cooked models (mirroring Assets/).</summary>
    public const string FolderName = "Cooked";

    public const int FormatVersion = 1;

    private static ReadOnlySpan<byte> Magic => "WISKOMDL"u8;

    /// <summary>Where the cooked copy of a project model lives: &lt;project&gt;/Cooked/&lt;asset path&gt;.wiskomodel.</summary>
    public static string PathFor(string projectRoot, string assetKey) =>
        Path.Combine(projectRoot, FolderName, assetKey.Replace('/', Path.DirectorySeparatorChar) + Extension);

    /// <summary>Writes the model (texture paths made relative to <paramref name="projectRoot"/>).</summary>
    public static void Write(Stream output, ImportedModel model, string projectRoot, bool compress = true)
    {
        CheckLayout();
        output.Write(Magic);
        using (var header = new BinaryWriter(output, Encoding.UTF8, leaveOpen: true))
        {
            header.Write(FormatVersion);
            header.Write((byte)(compress ? 1 : 0));
        }

        var body = compress ? new DeflateStream(output, CompressionLevel.Optimal, leaveOpen: true) : output;
        try
        {
            using var writer = new BinaryWriter(body, Encoding.UTF8, leaveOpen: true);
            WriteModel(writer, model, Path.GetFullPath(projectRoot));
        }
        finally
        {
            if (!ReferenceEquals(body, output))
            {
                body.Dispose(); // finishes the compressed body (the caller's stream stays open)
            }
        }
    }

    /// <summary>
    /// Reads a cooked model. <paramref name="sourcePath"/> becomes its <see cref="ImportedModel.SourcePath"/> (the original
    /// file's full path in the project, whether or not it is there); texture paths resolve against <paramref name="projectRoot"/>.
    /// Throws <see cref="InvalidDataException"/> for a file that is not a cooked model of a known version.
    /// </summary>
    public static ImportedModel Read(Stream input, string projectRoot, string sourcePath)
    {
        CheckLayout();
        Span<byte> magic = stackalloc byte[8];
        input.ReadExactly(magic);
        if (!magic.SequenceEqual(Magic))
        {
            throw new InvalidDataException("not a Wisko cooked model");
        }

        int version;
        byte compression;
        using (var header = new BinaryReader(input, Encoding.UTF8, leaveOpen: true))
        {
            version = header.ReadInt32();
            compression = header.ReadByte();
        }

        if (version != FormatVersion)
        {
            throw new InvalidDataException($"cooked model format {version} is not supported (this engine reads format {FormatVersion})");
        }

        if (compression > 1)
        {
            throw new InvalidDataException($"unknown compression {compression}");
        }

        var body = compression == 1 ? new DeflateStream(input, CompressionMode.Decompress, leaveOpen: true) : input;
        try
        {
            using var reader = new BinaryReader(body, Encoding.UTF8, leaveOpen: true);
            return ReadModel(reader, Path.GetFullPath(projectRoot), sourcePath);
        }
        finally
        {
            if (!ReferenceEquals(body, input))
            {
                body.Dispose();
            }
        }
    }

    public static ImportedModel ReadFile(string cookedPath, string projectRoot, string sourcePath)
    {
        using var stream = new FileStream(cookedPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
        return Read(stream, projectRoot, sourcePath);
    }

    // ------------------------------------------------------------------------------------------------- writing

    private static void WriteModel(BinaryWriter w, ImportedModel model, string projectRoot)
    {
        w.Write(model.SourceFormat);
        w.Write(model.Meshes.Count);
        foreach (var mesh in model.Meshes)
        {
            WriteMesh(w, mesh);
        }

        w.Write(model.Materials.Count);
        foreach (var material in model.Materials)
        {
            WriteMaterial(w, material, projectRoot);
        }

        w.Write(model.EmbeddedTextures.Count);
        foreach (var texture in model.EmbeddedTextures)
        {
            w.Write(texture.Name);
            w.Write(texture.IsEncoded);
            w.Write(texture.FormatHint);
            w.Write(texture.Width);
            w.Write(texture.Height);
            w.Write(texture.Data.Length);
            w.Write(texture.Data);
        }

        WriteNode(w, model.RootNode);
        WriteBounds(w, model.Bounds);
        w.Write(model.Warnings.Count);
        foreach (var warning in model.Warnings)
        {
            w.Write(warning);
        }

        w.Write(model.Animations.Count);
        foreach (var clip in model.Animations)
        {
            w.Write(clip.Name);
            w.Write(clip.DurationSeconds);
            w.Write(clip.UnsupportedChannelCount);
            w.Write(clip.Tracks.Count);
            foreach (var track in clip.Tracks)
            {
                w.Write(track.NodeName);
                WriteChannel(w, track.Translation);
                WriteChannel(w, track.Rotation);
                WriteChannel(w, track.Scale);
            }
        }
    }

    private static void WriteMesh(BinaryWriter w, ImportedMesh mesh)
    {
        w.Write(mesh.Name);
        WriteArray(w, mesh.Positions);
        WriteArray(w, mesh.Normals);
        WriteOptionalArray(w, mesh.Uv0);
        WriteOptionalArray(w, mesh.Tangents);
        WriteOptionalArray(w, mesh.Colors);
        WriteArray(w, mesh.Indices);
        w.Write(mesh.MaterialIndex);
        WriteBounds(w, mesh.Bounds);
        w.Write(mesh.MorphTargetCount);
        w.Write(mesh.Skin is not null);
        if (mesh.Skin is { } skin)
        {
            w.Write(skin.BoneNames.Count);
            foreach (var name in skin.BoneNames)
            {
                w.Write(name);
            }

            w.Write(skin.InverseBindMatrices.Length);
            foreach (var matrix in skin.InverseBindMatrices)
            {
                WriteMatrix(w, matrix);
            }

            WriteArray(w, skin.Joints);
            WriteArray(w, skin.Weights);
            w.Write(skin.TruncatedVertices);
            w.Write(skin.RenormalizedVertices);
            w.Write(skin.UnweightedVertices);
            w.Write(skin.InvalidWeights);
        }
    }

    private static void WriteMaterial(BinaryWriter w, ImportedMaterial m, string projectRoot)
    {
        w.Write(m.Name);
        WriteColor(w, m.BaseColor);
        WriteTexture(w, m.BaseColorTexture, projectRoot);
        WriteOptional(w, m.Metallic);
        WriteOptional(w, m.Roughness);
        WriteOptional(w, m.Shininess);
        WriteTexture(w, m.MetallicRoughnessTexture, projectRoot);
        WriteTexture(w, m.NormalTexture, projectRoot);
        w.Write(m.NormalScale);
        WriteTexture(w, m.OcclusionTexture, projectRoot);
        w.Write(m.OcclusionStrength);
        WriteColor(w, m.EmissiveColor);
        WriteTexture(w, m.EmissiveTexture, projectRoot);
        w.Write(m.EmissiveStrength);
        w.Write((int)m.AlphaMode);
        w.Write(m.AlphaCutoff);
        w.Write(m.Opacity);
        w.Write(m.DoubleSided);
        w.Write(m.Unlit);
        w.Write(m.UsesSecondUvSet);
    }

    private static void WriteTexture(BinaryWriter w, ImportedTextureReference? texture, string projectRoot)
    {
        w.Write(texture is not null);
        if (texture is null)
        {
            return;
        }

        w.Write(texture.SourcePath);
        w.Write(texture.EmbeddedIndex ?? -1);
        var relative = RelativeTexturePath(texture, projectRoot);
        w.Write(relative ?? string.Empty);
        w.Write(relative is not null && texture.ResolvedFileExists);
        w.Write((int)texture.WrapU);
        w.Write((int)texture.WrapV);
        w.Write(texture.UvIndex);
    }

    /// <summary>
    /// The texture file's path relative to the project ('/' separators), or null when it has none or it lies outside
    /// the project (another computer would not have it).
    /// </summary>
    public static string? RelativeTexturePath(ImportedTextureReference texture, string projectRoot)
    {
        if (texture.EmbeddedIndex is not null || texture.ResolvedPath is not { Length: > 0 } path)
        {
            return null;
        }

        try
        {
            var relative = Path.GetRelativePath(Path.GetFullPath(projectRoot), Path.GetFullPath(path));
            return Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                ? null
                : relative.Replace(Path.DirectorySeparatorChar, '/');
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    private static void WriteNode(BinaryWriter w, ImportedNode node)
    {
        w.Write(node.Name);
        WriteMatrix(w, node.LocalTransform);
        w.Write(node.MeshIndices.Count);
        foreach (var index in node.MeshIndices)
        {
            w.Write(index);
        }

        w.Write(node.Children.Count);
        foreach (var child in node.Children)
        {
            WriteNode(w, child);
        }
    }

    private static void WriteChannel<T>(BinaryWriter w, ImportedChannel<T> channel)
        where T : unmanaged
    {
        WriteArray(w, channel.Times);
        WriteArray(w, channel.Values);
        w.Write(channel.Step);
    }

    private static void WriteBounds(BinaryWriter w, ImportedBounds bounds)
    {
        WriteVector(w, bounds.Min);
        WriteVector(w, bounds.Max);
    }

    private static void WriteVector(BinaryWriter w, Vector3 v)
    {
        w.Write(v.X);
        w.Write(v.Y);
        w.Write(v.Z);
    }

    private static void WriteColor(BinaryWriter w, ColorRgba c)
    {
        w.Write(c.R);
        w.Write(c.G);
        w.Write(c.B);
        w.Write(c.A);
    }

    private static void WriteMatrix(BinaryWriter w, Matrix4 m)
    {
        w.Write(m.M11); w.Write(m.M12); w.Write(m.M13); w.Write(m.M14);
        w.Write(m.M21); w.Write(m.M22); w.Write(m.M23); w.Write(m.M24);
        w.Write(m.M31); w.Write(m.M32); w.Write(m.M33); w.Write(m.M34);
        w.Write(m.M41); w.Write(m.M42); w.Write(m.M43); w.Write(m.M44);
    }

    private static void WriteOptional(BinaryWriter w, float? value)
    {
        w.Write(value.HasValue);
        if (value is { } v)
        {
            w.Write(v);
        }
    }

    private static void WriteArray<T>(BinaryWriter w, T[] values)
        where T : unmanaged
    {
        w.Write(values.Length);
        w.Write(MemoryMarshal.AsBytes(values.AsSpan()));
    }

    private static void WriteOptionalArray<T>(BinaryWriter w, T[]? values)
        where T : unmanaged
    {
        w.Write(values is not null);
        if (values is not null)
        {
            WriteArray(w, values);
        }
    }

    // ------------------------------------------------------------------------------------------------- reading

    private static ImportedModel ReadModel(BinaryReader r, string projectRoot, string sourcePath)
    {
        var format = r.ReadString();
        var meshes = new ImportedMesh[Count(r)];
        for (var i = 0; i < meshes.Length; i++)
        {
            meshes[i] = ReadMesh(r);
        }

        var materials = new ImportedMaterial[Count(r)];
        for (var i = 0; i < materials.Length; i++)
        {
            materials[i] = ReadMaterial(r, projectRoot);
        }

        var embedded = new ImportedEmbeddedTexture[Count(r)];
        for (var i = 0; i < embedded.Length; i++)
        {
            embedded[i] = new ImportedEmbeddedTexture
            {
                Name = r.ReadString(),
                IsEncoded = r.ReadBoolean(),
                FormatHint = r.ReadString(),
                Width = r.ReadInt32(),
                Height = r.ReadInt32(),
                Data = ReadBytes(r)
            };
        }

        var root = ReadNode(r, 0);
        var bounds = ReadBounds(r);
        var warnings = new string[Count(r)];
        for (var i = 0; i < warnings.Length; i++)
        {
            warnings[i] = r.ReadString();
        }

        var clips = new ImportedAnimation[Count(r)];
        for (var i = 0; i < clips.Length; i++)
        {
            var name = r.ReadString();
            var duration = r.ReadDouble();
            var unsupported = r.ReadInt32();
            var tracks = new ImportedNodeTrack[Count(r)];
            for (var t = 0; t < tracks.Length; t++)
            {
                tracks[t] = new ImportedNodeTrack
                {
                    NodeName = r.ReadString(),
                    Translation = ReadChannel<Vector3>(r),
                    Rotation = ReadChannel<Quaternion>(r),
                    Scale = ReadChannel<Vector3>(r)
                };
            }

            clips[i] = new ImportedAnimation { Name = name, DurationSeconds = duration, UnsupportedChannelCount = unsupported, Tracks = tracks };
        }

        return new ImportedModel
        {
            SourcePath = sourcePath,
            SourceFormat = format,
            Meshes = meshes,
            Materials = materials,
            EmbeddedTextures = embedded,
            RootNode = root,
            Bounds = bounds,
            Warnings = warnings,
            Animations = clips
        };
    }

    private static ImportedMesh ReadMesh(BinaryReader r)
    {
        var name = r.ReadString();
        var positions = ReadArray<Vector3>(r);
        var normals = ReadArray<Vector3>(r);
        var uv = ReadOptionalArray<TexCoord>(r);
        var tangents = ReadOptionalArray<float>(r);
        var colors = ReadOptionalArray<ColorRgba>(r);
        var indices = ReadArray<uint>(r);
        var materialIndex = r.ReadInt32();
        var bounds = ReadBounds(r);
        var morphTargets = r.ReadInt32();
        ImportedSkin? skin = null;
        if (r.ReadBoolean())
        {
            var bones = new string[Count(r)];
            for (var i = 0; i < bones.Length; i++)
            {
                bones[i] = r.ReadString();
            }

            var inverse = new Matrix4[Count(r)];
            for (var i = 0; i < inverse.Length; i++)
            {
                inverse[i] = ReadMatrix(r);
            }

            skin = new ImportedSkin
            {
                BoneNames = bones,
                InverseBindMatrices = inverse,
                Joints = ReadArray<ushort>(r),
                Weights = ReadArray<float>(r),
                TruncatedVertices = r.ReadInt32(),
                RenormalizedVertices = r.ReadInt32(),
                UnweightedVertices = r.ReadInt32(),
                InvalidWeights = r.ReadInt32()
            };
        }

        if (normals.Length != positions.Length || uv is not null && uv.Length != positions.Length
            || colors is not null && colors.Length != positions.Length || indices.Length % 3 != 0)
        {
            throw new InvalidDataException($"mesh '{name}': its vertex streams do not match");
        }

        return new ImportedMesh
        {
            Name = name, Positions = positions, Normals = normals, Uv0 = uv, Tangents = tangents, Colors = colors, Indices = indices,
            MaterialIndex = materialIndex, Bounds = bounds, Skin = skin, MorphTargetCount = morphTargets
        };
    }

    private static ImportedMaterial ReadMaterial(BinaryReader r, string projectRoot) => new()
    {
        Name = r.ReadString(),
        BaseColor = ReadColor(r),
        BaseColorTexture = ReadTexture(r, projectRoot),
        Metallic = ReadOptional(r),
        Roughness = ReadOptional(r),
        Shininess = ReadOptional(r),
        MetallicRoughnessTexture = ReadTexture(r, projectRoot),
        NormalTexture = ReadTexture(r, projectRoot),
        NormalScale = r.ReadSingle(),
        OcclusionTexture = ReadTexture(r, projectRoot),
        OcclusionStrength = r.ReadSingle(),
        EmissiveColor = ReadColor(r),
        EmissiveTexture = ReadTexture(r, projectRoot),
        EmissiveStrength = r.ReadSingle(),
        AlphaMode = (ImportedAlphaMode)r.ReadInt32(),
        AlphaCutoff = r.ReadSingle(),
        Opacity = r.ReadSingle(),
        DoubleSided = r.ReadBoolean(),
        Unlit = r.ReadBoolean(),
        UsesSecondUvSet = r.ReadBoolean()
    };

    private static ImportedTextureReference? ReadTexture(BinaryReader r, string projectRoot)
    {
        if (!r.ReadBoolean())
        {
            return null;
        }

        var source = r.ReadString();
        var embedded = r.ReadInt32();
        var relative = r.ReadString();
        var existed = r.ReadBoolean();
        var wrapU = (TextureWrap)r.ReadInt32();
        var wrapV = (TextureWrap)r.ReadInt32();
        var uvIndex = r.ReadInt32();
        string? resolved = null;
        if (relative.Length > 0)
        {
            resolved = Path.GetFullPath(Path.Combine(projectRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!resolved.StartsWith(projectRoot.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"a texture path leaves the project ({relative})");
            }
        }

        return new ImportedTextureReference
        {
            SourcePath = source,
            EmbeddedIndex = embedded >= 0 ? embedded : null,
            ResolvedPath = resolved,
            ResolvedFileExists = existed && resolved is not null && File.Exists(resolved),
            WrapU = wrapU,
            WrapV = wrapV,
            UvIndex = uvIndex
        };
    }

    private static ImportedNode ReadNode(BinaryReader r, int depth)
    {
        if (depth > 1024)
        {
            throw new InvalidDataException("the node hierarchy is too deep");
        }

        var name = r.ReadString();
        var transform = ReadMatrix(r);
        var meshes = new int[Count(r)];
        for (var i = 0; i < meshes.Length; i++)
        {
            meshes[i] = r.ReadInt32();
        }

        var children = new ImportedNode[Count(r)];
        for (var i = 0; i < children.Length; i++)
        {
            children[i] = ReadNode(r, depth + 1);
        }

        return new ImportedNode { Name = name, LocalTransform = transform, MeshIndices = meshes, Children = children };
    }

    private static ImportedChannel<T> ReadChannel<T>(BinaryReader r)
        where T : unmanaged
    {
        var times = ReadArray<float>(r);
        var values = ReadArray<T>(r);
        var step = r.ReadBoolean();
        return times.Length == 0 && values.Length == 0 && !step ? ImportedChannel<T>.Empty : new ImportedChannel<T>(times, values, step);
    }

    private static ImportedBounds ReadBounds(BinaryReader r) => new(ReadVector(r), ReadVector(r));

    private static Vector3 ReadVector(BinaryReader r) => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

    private static ColorRgba ReadColor(BinaryReader r) => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

    private static Matrix4 ReadMatrix(BinaryReader r) => new(
        r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle(),
        r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle(),
        r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle(),
        r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

    private static float? ReadOptional(BinaryReader r) => r.ReadBoolean() ? r.ReadSingle() : null;

    private static int Count(BinaryReader r)
    {
        var count = r.ReadInt32();
        if (count < 0 || count > 64_000_000)
        {
            throw new InvalidDataException($"a count of {count} is not possible");
        }

        return count;
    }

    private static byte[] ReadBytes(BinaryReader r)
    {
        var length = Count(r);
        var bytes = new byte[length];
        r.BaseStream.ReadExactly(bytes);
        return bytes;
    }

    private static T[] ReadArray<T>(BinaryReader r)
        where T : unmanaged
    {
        var count = Count(r);
        if ((long)count * Unsafe.SizeOf<T>() > int.MaxValue)
        {
            throw new InvalidDataException("an array is too large");
        }

        var values = new T[count];
        r.BaseStream.ReadExactly(MemoryMarshal.AsBytes(values.AsSpan()));
        return values;
    }

    private static T[]? ReadOptionalArray<T>(BinaryReader r)
        where T : unmanaged =>
        r.ReadBoolean() ? ReadArray<T>(r) : null;

    // The raw-array layout assumes these sizes (true for the plain float structs on every .NET platform).
    private static void CheckLayout()
    {
        if (Unsafe.SizeOf<Vector3>() != 12 || Unsafe.SizeOf<TexCoord>() != 8 || Unsafe.SizeOf<ColorRgba>() != 16
            || Unsafe.SizeOf<Quaternion>() != 16 || !BitConverter.IsLittleEndian)
        {
            throw new PlatformNotSupportedException("cooked models need little-endian float structs of the usual sizes");
        }
    }

    // ------------------------------------------------------------------------------------------------- checking

    /// <summary>
    /// Whether two decoded models are the same in everything a cooked file keeps (every value bit for bit). Texture paths
    /// are compared as written in the file and by their place in the project (<paramref name="projectRoot"/>). The first
    /// difference is described.
    /// </summary>
    public static bool Equivalent(ImportedModel a, ImportedModel b, string projectRoot, out string? difference)
    {
        difference = FirstDifference(a, b, Path.GetFullPath(projectRoot));
        return difference is null;
    }

    private static string? FirstDifference(ImportedModel a, ImportedModel b, string projectRoot)
    {
        if (a.SourceFormat != b.SourceFormat)
        {
            return "source format";
        }

        if (a.Meshes.Count != b.Meshes.Count)
        {
            return "mesh count";
        }

        for (var i = 0; i < a.Meshes.Count; i++)
        {
            if (MeshDifference(a.Meshes[i], b.Meshes[i]) is { } d)
            {
                return $"mesh {i} ({a.Meshes[i].Name}): {d}";
            }
        }

        if (a.Materials.Count != b.Materials.Count)
        {
            return "material count";
        }

        for (var i = 0; i < a.Materials.Count; i++)
        {
            if (MaterialDifference(a.Materials[i], b.Materials[i], projectRoot) is { } d)
            {
                return $"material {i} ({a.Materials[i].Name}): {d}";
            }
        }

        if (a.EmbeddedTextures.Count != b.EmbeddedTextures.Count)
        {
            return "embedded image count";
        }

        for (var i = 0; i < a.EmbeddedTextures.Count; i++)
        {
            var x = a.EmbeddedTextures[i];
            var y = b.EmbeddedTextures[i];
            if (x.Name != y.Name || x.IsEncoded != y.IsEncoded || x.FormatHint != y.FormatHint || x.Width != y.Width || x.Height != y.Height
                || !x.Data.AsSpan().SequenceEqual(y.Data))
            {
                return $"embedded image {i}";
            }
        }

        if (NodeDifference(a.RootNode, b.RootNode) is { } nodeDifference)
        {
            return nodeDifference;
        }

        if (!Same(a.Bounds, b.Bounds))
        {
            return "bounds";
        }

        if (!a.Warnings.SequenceEqual(b.Warnings))
        {
            return "warnings";
        }

        if (a.Animations.Count != b.Animations.Count)
        {
            return "animation count";
        }

        for (var i = 0; i < a.Animations.Count; i++)
        {
            var x = a.Animations[i];
            var y = b.Animations[i];
            if (x.Name != y.Name || BitConverter.DoubleToInt64Bits(x.DurationSeconds) != BitConverter.DoubleToInt64Bits(y.DurationSeconds)
                || x.UnsupportedChannelCount != y.UnsupportedChannelCount || x.Tracks.Count != y.Tracks.Count)
            {
                return $"animation {i} ({x.Name})";
            }

            for (var t = 0; t < x.Tracks.Count; t++)
            {
                var p = x.Tracks[t];
                var q = y.Tracks[t];
                if (p.NodeName != q.NodeName || !SameChannel(p.Translation, q.Translation) || !SameChannel(p.Rotation, q.Rotation)
                    || !SameChannel(p.Scale, q.Scale))
                {
                    return $"animation {i} ({x.Name}) track {t} ({p.NodeName})";
                }
            }
        }

        return null;
    }

    private static string? MeshDifference(ImportedMesh a, ImportedMesh b)
    {
        if (a.Name != b.Name) return "name";
        if (!SameArray(a.Positions, b.Positions)) return "positions";
        if (!SameArray(a.Normals, b.Normals)) return "normals";
        if (!SameArray(a.Uv0, b.Uv0)) return "UVs";
        if (!SameArray(a.Tangents, b.Tangents)) return "tangents";
        if (!SameArray(a.Colors, b.Colors)) return "colours";
        if (!SameArray(a.Indices, b.Indices)) return "indices";
        if (a.MaterialIndex != b.MaterialIndex) return "material index";
        if (!Same(a.Bounds, b.Bounds)) return "bounds";
        if (a.MorphTargetCount != b.MorphTargetCount) return "morph targets";
        if ((a.Skin is null) != (b.Skin is null)) return "skin";
        if (a.Skin is { } s && b.Skin is { } t)
        {
            if (!s.BoneNames.SequenceEqual(t.BoneNames) || !SameArray(s.InverseBindMatrices.SelectMany(Floats).ToArray(), t.InverseBindMatrices.SelectMany(Floats).ToArray())
                || !SameArray(s.Joints, t.Joints) || !SameArray(s.Weights, t.Weights) || s.TruncatedVertices != t.TruncatedVertices
                || s.RenormalizedVertices != t.RenormalizedVertices || s.UnweightedVertices != t.UnweightedVertices || s.InvalidWeights != t.InvalidWeights)
            {
                return "skin";
            }
        }

        return null;
    }

    private static string? MaterialDifference(ImportedMaterial a, ImportedMaterial b, string projectRoot)
    {
        if (a.Name != b.Name || !SameColor(a.BaseColor, b.BaseColor) || !SameOptional(a.Metallic, b.Metallic) || !SameOptional(a.Roughness, b.Roughness)
            || !SameOptional(a.Shininess, b.Shininess) || !SameFloat(a.NormalScale, b.NormalScale) || !SameFloat(a.OcclusionStrength, b.OcclusionStrength)
            || !SameColor(a.EmissiveColor, b.EmissiveColor) || !SameFloat(a.EmissiveStrength, b.EmissiveStrength) || a.AlphaMode != b.AlphaMode
            || !SameFloat(a.AlphaCutoff, b.AlphaCutoff) || !SameFloat(a.Opacity, b.Opacity) || a.DoubleSided != b.DoubleSided || a.Unlit != b.Unlit
            || a.UsesSecondUvSet != b.UsesSecondUvSet)
        {
            return "values";
        }

        if (!SameTexture(a.BaseColorTexture, b.BaseColorTexture, projectRoot)) return "base colour texture";
        if (!SameTexture(a.MetallicRoughnessTexture, b.MetallicRoughnessTexture, projectRoot)) return "metallic-roughness texture";
        if (!SameTexture(a.NormalTexture, b.NormalTexture, projectRoot)) return "normal texture";
        if (!SameTexture(a.OcclusionTexture, b.OcclusionTexture, projectRoot)) return "occlusion texture";
        if (!SameTexture(a.EmissiveTexture, b.EmissiveTexture, projectRoot)) return "emissive texture";
        return null;
    }

    private static bool SameTexture(ImportedTextureReference? a, ImportedTextureReference? b, string projectRoot)
    {
        if (a is null || b is null)
        {
            return a is null && b is null;
        }

        return a.SourcePath == b.SourcePath && a.EmbeddedIndex == b.EmbeddedIndex && a.WrapU == b.WrapU && a.WrapV == b.WrapV && a.UvIndex == b.UvIndex
            && RelativeTexturePath(a, projectRoot) == RelativeTexturePath(b, projectRoot);
    }

    private static string? NodeDifference(ImportedNode a, ImportedNode b)
    {
        if (a.Name != b.Name || !SameArray(Floats(a.LocalTransform).ToArray(), Floats(b.LocalTransform).ToArray())
            || !a.MeshIndices.SequenceEqual(b.MeshIndices) || a.Children.Count != b.Children.Count)
        {
            return $"node {a.Name}";
        }

        for (var i = 0; i < a.Children.Count; i++)
        {
            if (NodeDifference(a.Children[i], b.Children[i]) is { } d)
            {
                return d;
            }
        }

        return null;
    }

    private static IEnumerable<float> Floats(Matrix4 m) =>
    [
        m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24, m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44
    ];

    private static bool SameChannel<T>(ImportedChannel<T> a, ImportedChannel<T> b)
        where T : unmanaged =>
        a.Step == b.Step && SameArray(a.Times, b.Times) && SameArray(a.Values, b.Values);

    // Bit for bit (so NaN equals the same NaN and -0 differs from +0, as a byte copy would keep them).
    private static bool SameArray<T>(T[]? a, T[]? b)
        where T : unmanaged =>
        a is null || b is null ? a is null && b is null : MemoryMarshal.AsBytes(a.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(b.AsSpan()));

    private static bool SameFloat(float a, float b) => BitConverter.SingleToInt32Bits(a) == BitConverter.SingleToInt32Bits(b);

    private static bool SameOptional(float? a, float? b) => a.HasValue == b.HasValue && (!a.HasValue || SameFloat(a.Value, b!.Value));

    private static bool SameColor(ColorRgba a, ColorRgba b) => SameFloat(a.R, b.R) && SameFloat(a.G, b.G) && SameFloat(a.B, b.B) && SameFloat(a.A, b.A);

    private static bool Same(ImportedBounds a, ImportedBounds b) =>
        SameFloat(a.Min.X, b.Min.X) && SameFloat(a.Min.Y, b.Min.Y) && SameFloat(a.Min.Z, b.Min.Z)
        && SameFloat(a.Max.X, b.Max.X) && SameFloat(a.Max.Y, b.Max.Y) && SameFloat(a.Max.Z, b.Max.Z);
}
