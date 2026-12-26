using System.Runtime.CompilerServices;
using Wisko.Engine.Assets;
using Wisko.Engine.Assets.Importing;
using Wisko.Engine.Math;

namespace Wisko.Engine.Physics;

/// <summary>
/// An imported model's geometry for colliders, in model space (node transforms applied, bind pose for skinned meshes):
/// one piece per mesh instance (a mesh used by a node), with its points and triangles, and the closed-mesh volume.
/// Built once per model asset and kept as long as the asset lives.
/// </summary>
internal sealed class ModelColliderGeometry
{
    private static readonly ConditionalWeakTable<ModelAsset, ModelColliderGeometry> Cache = new();

    private ModelColliderGeometry(List<Piece> pieces, Vector3 boundsCenter, Vector3 boundsSize)
    {
        Pieces = pieces;
        BoundsCenter = boundsCenter;
        BoundsSize = boundsSize;
        foreach (var piece in pieces)
        {
            TriangleCount += piece.Indices.Length / 3;
            VertexCount += piece.Points.Length;
        }

        // The signed volume of closed pieces (divergence theorem); open pieces add little or cancel. The caller clamps it.
        double volume = 0;
        foreach (var piece in pieces)
        {
            volume += global::System.Math.Abs(piece.SignedVolume);
        }

        Volume = (float)volume;
    }

    /// <summary>One mesh instance: its points in model space and its triangles (indices into Points).</summary>
    public sealed record Piece(Vector3[] Points, uint[] Indices, double SignedVolume);

    public IReadOnlyList<Piece> Pieces { get; }

    public Vector3 BoundsCenter { get; }

    public Vector3 BoundsSize { get; }

    public int TriangleCount { get; }

    public int VertexCount { get; }

    /// <summary>Model-space volume of its closed pieces (0 when it has none: open sheets, planes).</summary>
    public float Volume { get; }

    public static ModelColliderGeometry For(ModelAsset asset) => Cache.GetValue(asset, Build);

    private static ModelColliderGeometry Build(ModelAsset asset)
    {
        var model = asset.Model;
        var pieces = new List<Piece>();
        Collect(model.RootNode, Matrix4.Identity, model.Meshes, pieces);
        var bounds = asset.Bounds;
        var center = bounds.IsEmpty ? Vector3.Zero : (bounds.Min + bounds.Max) * 0.5f;
        var size = bounds.IsEmpty ? new Vector3(1f, 1f, 1f) : bounds.Size;
        return new ModelColliderGeometry(pieces, center, size);
    }

    private static void Collect(ImportedNode node, Matrix4 parent, IReadOnlyList<ImportedMesh> meshes, List<Piece> pieces)
    {
        var world = Matrix4.Multiply(parent, node.LocalTransform);
        foreach (var meshIndex in node.MeshIndices)
        {
            if (meshIndex < 0 || meshIndex >= meshes.Count)
            {
                continue;
            }

            var mesh = meshes[meshIndex];
            if (mesh.Positions.Length == 0 || mesh.Indices.Length < 3)
            {
                continue;
            }

            var points = new Vector3[mesh.Positions.Length];
            for (var i = 0; i < points.Length; i++)
            {
                var p = mesh.Positions[i];
                points[i] = new Vector3(
                    world.M11 * p.X + world.M12 * p.Y + world.M13 * p.Z + world.M14,
                    world.M21 * p.X + world.M22 * p.Y + world.M23 * p.Z + world.M24,
                    world.M31 * p.X + world.M32 * p.Y + world.M33 * p.Z + world.M34);
            }

            var count = mesh.Indices.Length / 3 * 3;
            var indices = count == mesh.Indices.Length ? mesh.Indices : mesh.Indices[..count];
            double signed = 0;
            for (var t = 0; t < count; t += 3)
            {
                if (indices[t] >= points.Length || indices[t + 1] >= points.Length || indices[t + 2] >= points.Length)
                {
                    continue;
                }

                var a = points[indices[t]];
                var b = points[indices[t + 1]];
                var c = points[indices[t + 2]];
                signed += (a.X * (b.Y * c.Z - b.Z * c.Y) - a.Y * (b.X * c.Z - b.Z * c.X) + a.Z * (b.X * c.Y - b.Y * c.X)) / 6.0;
            }

            pieces.Add(new Piece(points, indices, signed));
        }

        foreach (var child in node.Children)
        {
            Collect(child, world, meshes, pieces);
        }
    }
}
