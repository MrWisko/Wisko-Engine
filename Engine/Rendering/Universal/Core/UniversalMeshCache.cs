using Wisko.Engine.Assets;
using Wisko.Engine.Math;
using Wisko.Engine.World;

namespace Wisko.Engine.Rendering.Universal;

/// <summary>
/// The Universal renderer's GPU meshes. One mesh per primitive shape, shared by every Part of that shape (size,
/// colour and material are per-draw uniforms, so recolouring or restyling never rebuilds a mesh); one static and, for
/// skinned meshes, one skinned mesh per model asset mesh, shared by every instance (tint, materials and pose are per
/// draw); and the environment's meshes. Created on first use; released with <see cref="Clear"/> (project change,
/// shutdown) and, for assets no longer drawn, by <see cref="ReleaseUnused"/>.
/// </summary>
internal sealed class UniversalMeshCache(IUniversalMeshFactory factory) : IDisposable
{
    private readonly Dictionary<ShapeType, IUniversalMesh> _primitives = new();
    private readonly Dictionary<ModelAsset, ModelMeshes> _models = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<SceneObject, IUniversalMesh?> _environment = new(ReferenceEqualityComparer.Instance);

    /// <summary>Model assets with GPU meshes, plus primitive and environment meshes (for the statistics).</summary>
    public int Count => _models.Count + _primitives.Count + _environment.Count + _decals.Count;

    // Each Part's decal meshes, rebuilt when its decal list changes (a new list object).
    private readonly Dictionary<Part, DecalMeshes> _decals = new(ReferenceEqualityComparer.Instance);

    private sealed class DecalMeshes(IReadOnlyList<PartDecal> source, ShapeType shape, ModelAsset? asset, List<(IUniversalMesh Mesh, PartDecal Decal)> meshes)
    {
        public IReadOnlyList<PartDecal> Source { get; } = source;
        public ShapeType Shape { get; } = shape;
        public ModelAsset? Asset { get; } = asset;
        public List<(IUniversalMesh Mesh, PartDecal Decal)> Meshes { get; } = meshes;
        public bool Used { get; set; }
    }

    /// <summary>
    /// The Part's decals as meshes in its mesh space. Consecutive decals with the same look (picture, tint, opacity,
    /// roughness, metallic) share one mesh, in list order: one draw instead of one per decal,
    /// and the same image, since a run draws its decals in the same order with the same material.
    /// </summary>
    public IReadOnlyList<(IUniversalMesh Mesh, PartDecal Decal)> Decals(Part part)
    {
        var source = part.Decals!;
        var asset = part.Model?.Asset;
        if (_decals.TryGetValue(part, out var cached) && ReferenceEquals(cached.Source, source) && cached.Shape == part.ShapeType
            && ReferenceEquals(cached.Asset, asset))
        {
            cached.Used = true;
            return cached.Meshes;
        }

        if (cached is not null)
        {
            foreach (var (mesh, _) in cached.Meshes)
            {
                mesh.Dispose();
            }
        }

        var meshes = new List<(IUniversalMesh, PartDecal)>();
        var run = new List<DecalGeometry.Result>();
        PartDecal? runLook = null;
        foreach (var decal in source)
        {
            var g = Wisko.Engine.Graphics.Decals.Geometry(part, decal);
            if (g.TriangleCount == 0)
            {
                continue;
            }

            if (runLook is not null && !SameLook(runLook, decal))
            {
                AddRun();
            }

            runLook ??= decal;
            run.Add(g);
        }

        AddRun();

        _decals[part] = new DecalMeshes(source, part.ShapeType, asset, meshes) { Used = true };
        return meshes;

        // One mesh for the run so far (its decals' triangles one after another).
        void AddRun()
        {
            if (runLook is null || run.Count == 0)
            {
                return;
            }

            var positions = run.SelectMany(r => r.Positions).ToArray();
            var normals = run.SelectMany(r => r.Normals).ToArray();
            var uvs = run.SelectMany(r => r.Uvs).ToArray();
            var indices = new uint[run.Sum(r => r.Indices.Length)];
            uint offset = 0;
            var at = 0;
            foreach (var r in run)
            {
                foreach (var index in r.Indices)
                {
                    indices[at++] = index + offset;
                }

                offset += (uint)r.Positions.Length;
            }

            var vertices = MeshBuilder.Interleave(positions, normals, uvs, null, null, indices);
            meshes.Add((factory.Create($"Decal.{part.Name}", vertices, indices, skinned: false), runLook));
            run.Clear();
            runLook = null;
        }
    }

    private static bool SameLook(PartDecal a, PartDecal b) =>
        a.Texture == b.Texture && a.Color.Equals(b.Color) && a.Opacity.Equals(b.Opacity) && a.Roughness.Equals(b.Roughness) && a.Metallic.Equals(b.Metallic);

    public IUniversalMesh Primitive(ShapeType shape)
    {
        if (!Enum.IsDefined(shape))
        {
            shape = ShapeType.Block;
        }

        if (!_primitives.TryGetValue(shape, out var mesh))
        {
            var (vertices, indices) = UniversalPrimitives.Create(shape);
            mesh = factory.Create($"Primitive.{shape}", vertices, indices, skinned: false);
            _primitives[shape] = mesh;
        }

        return mesh;
    }

    /// <summary>A model mesh: rigid (node transform applies) or skinned (bone palette applies).</summary>
    public IUniversalMesh ModelMesh(ModelAsset asset, int meshIndex, bool skinned)
    {
        if (!_models.TryGetValue(asset, out var meshes))
        {
            meshes = new ModelMeshes(asset.Model.Meshes.Count);
            _models[asset] = meshes;
        }

        meshes.Used = true;
        var slot = skinned ? meshes.Skinned : meshes.Static;
        return slot[meshIndex] ??= BuildModelMesh(asset, meshIndex, skinned);
    }

    /// <summary>
    /// The model's rigid submeshes chosen by <paramref name="mask"/> (bit d = asset.Draws[d]) merged into one mesh in the
    /// model's space (rest node transforms applied), for shadow maps only (static shadow batching). Kept with the
    /// model's other meshes and released with them.
    /// </summary>
    public IUniversalMesh ShadowMesh(ModelAsset asset, ulong mask)
    {
        if (!_models.TryGetValue(asset, out var meshes))
        {
            meshes = new ModelMeshes(asset.Model.Meshes.Count);
            _models[asset] = meshes;
        }

        meshes.Used = true;
        if (meshes.Shadow.TryGetValue(mask, out var cached))
        {
            return cached;
        }

        // Positions only, welded: a flat-shaded mesh repeats each corner once per face, which shadows do not need.
        var positions = new List<float>();
        var welded = new Dictionary<(float, float, float), uint>();
        var indices = new List<uint>();
        for (var d = 0; d < asset.Draws.Count && d < 64; d++)
        {
            if ((mask & (1UL << d)) == 0)
            {
                continue;
            }

            var draw = asset.Draws[d];
            var source = asset.Model.Meshes[draw.MeshIndex];
            var m = draw.Transform;
            var map = new uint[source.Positions.Length];
            for (var v = 0; v < source.Positions.Length; v++)
            {
                var p = source.Positions[v];
                var key = (m.M11 * p.X + m.M12 * p.Y + m.M13 * p.Z + m.M14,
                    m.M21 * p.X + m.M22 * p.Y + m.M23 * p.Z + m.M24,
                    m.M31 * p.X + m.M32 * p.Y + m.M33 * p.Z + m.M34);
                if (!welded.TryGetValue(key, out var index))
                {
                    index = (uint)(positions.Count / 3);
                    welded[key] = index;
                    positions.Add(key.Item1);
                    positions.Add(key.Item2);
                    positions.Add(key.Item3);
                }

                map[v] = index;
            }

            foreach (var index in source.Indices)
            {
                indices.Add(map[index]);
            }
        }

        var mesh = factory.CreateDepthOnly($"{asset.AssetPath}#shadow-{mask:x}", positions.ToArray(), indices.ToArray());
        meshes.Shadow[mask] = mesh;
        return mesh;
    }

    /// <summary>The environment object's lit mesh (flat normals per triangle), or null for line meshes.</summary>
    public IUniversalMesh? Environment(SceneObject obj)
    {
        if (_environment.TryGetValue(obj, out var mesh))
        {
            return mesh;
        }

        mesh = obj.SourceTriangles is { Length: >= 3 } triangles ? BuildEnvironmentMesh(obj.Name, triangles) : null;
        _environment[obj] = mesh;
        return mesh;
    }

    /// <summary>Releases the meshes of assets not drawn since the previous call.</summary>
    public void ReleaseUnused()
    {
        foreach (var (part, entry) in _decals.ToList())
        {
            if (entry.Used)
            {
                entry.Used = false;
                continue;
            }

            foreach (var (mesh, _) in entry.Meshes)
            {
                mesh.Dispose();
            }

            _decals.Remove(part);
        }

        List<ModelAsset>? unused = null;
        foreach (var (asset, meshes) in _models)
        {
            if (meshes.Used)
            {
                meshes.Used = false;
            }
            else
            {
                (unused ??= []).Add(asset);
            }
        }

        foreach (var asset in unused ?? [])
        {
            _models[asset].Dispose();
            _models.Remove(asset);
        }
    }

    /// <summary>Releases environment meshes of scene objects that are gone (the scene was recomposed).</summary>
    public void RetainEnvironment(IReadOnlyList<SceneObject> current)
    {
        var keep = current.ToHashSet(ReferenceEqualityComparer.Instance);
        foreach (var obj in _environment.Keys.Where(o => !keep.Contains(o)).ToList())
        {
            _environment[obj]?.Dispose();
            _environment.Remove(obj);
        }
    }

    public void Clear()
    {
        foreach (var mesh in _primitives.Values)
        {
            mesh.Dispose();
        }

        _primitives.Clear();
        foreach (var meshes in _models.Values)
        {
            meshes.Dispose();
        }

        _models.Clear();
        foreach (var mesh in _environment.Values)
        {
            mesh?.Dispose();
        }

        _environment.Clear();
        foreach (var entry in _decals.Values)
        {
            foreach (var (mesh, _) in entry.Meshes)
            {
                mesh.Dispose();
            }
        }

        _decals.Clear();
    }

    public void Dispose() => Clear();

    private IUniversalMesh BuildModelMesh(ModelAsset asset, int meshIndex, bool skinned)
    {
        var mesh = asset.Model.Meshes[meshIndex];
        var uvs = mesh.Uv0?.Select(t => (t.U, t.V)).ToArray();
        var colors = mesh.Colors?.Select(c => (c.R, c.G, c.B, c.A)).ToArray();
        float[]? joints = null;
        float[]? weights = null;
        if (skinned && mesh.Skin is { } skin)
        {
            joints = skin.Joints.Select(j => (float)j).ToArray();
            weights = skin.Weights;
        }

        var data = MeshBuilder.Interleave(mesh.Positions, mesh.Normals, uvs, mesh.Tangents, colors, mesh.Indices, joints, weights);
        return factory.Create($"{asset.AssetPath}#{meshIndex}{(skinned ? "_Skinned" : string.Empty)}", data, mesh.Indices, skinned && joints is not null);
    }

    private IUniversalMesh BuildEnvironmentMesh(string name, Vertex[] triangles)
    {
        var count = triangles.Length / 3 * 3;
        var positions = new Vector3[count];
        var normals = new Vector3[count];
        var uvs = new (float U, float V)[count];
        var colors = new (float R, float G, float B, float A)[count];
        var indices = new uint[count];
        for (var i = 0; i < count; i += 3)
        {
            var a = triangles[i].Position;
            var b = triangles[i + 1].Position;
            var c = triangles[i + 2].Position;
            var n = Vector3.Cross(b - a, c - a);
            n = n.Length > 1e-12f ? n.Normalized() : Vector3.UnitY;
            for (var k = 0; k < 3; k++)
            {
                var v = triangles[i + k];
                positions[i + k] = v.Position;
                normals[i + k] = v.Normal.Length > 1e-6f ? v.Normal.Normalized() : n;
                // A texture would tile every 8 studs, projected like the Studs mapping.
                var (u, w) = UniversalPrimitives.Project(v.Position / 8f, normals[i + k]);
                uvs[i + k] = (u, w);
                colors[i + k] = (v.Color.X, v.Color.Y, v.Color.Z, 1f);
                indices[i + k] = (uint)(i + k);
            }
        }

        var data = MeshBuilder.Interleave(positions, normals, uvs, null, colors, indices);
        return factory.Create($"Environment.{name}", data, indices, skinned: false);
    }

    private sealed class ModelMeshes(int count) : IDisposable
    {
        public IUniversalMesh?[] Static { get; } = new IUniversalMesh?[count];

        public IUniversalMesh?[] Skinned { get; } = new IUniversalMesh?[count];

        public bool Used { get; set; } = true;

        /// <summary>Merged shadow meshes by submesh mask.</summary>
        public Dictionary<ulong, IUniversalMesh> Shadow { get; } = [];

        public void Dispose()
        {
            foreach (var mesh in Static.Concat(Skinned).Concat(Shadow.Values))
            {
                mesh?.Dispose();
            }

            Shadow.Clear();
        }
    }
}
