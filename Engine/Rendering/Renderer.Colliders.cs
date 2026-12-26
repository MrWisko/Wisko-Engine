using OpenTK.Graphics.OpenGL4;
using Wisko.Engine.Math;
using Wisko.Engine.Physics;
using Wisko.Engine.World;

namespace Wisko.Engine.Rendering;

// Show Colliders (Physics panel ▸ View): the colliders physics gives the selected Parts (every Part when
// nothing is selected), drawn as lines over the scene: green anchored, orange moving, violet triggers, grey when they
// do not collide. OpenGL; the Metal editor does not draw them yet.
public sealed partial class Renderer
{
    private const int MaxColliderSegments = 60_000;
    private static readonly Vector3 ColliderStatic = new(0.25f, 0.95f, 0.45f);
    private static readonly Vector3 ColliderMoving = new(1f, 0.62f, 0.15f);
    private static readonly Vector3 ColliderTrigger = new(0.75f, 0.45f, 1f);
    private static readonly Vector3 ColliderOff = new(0.6f, 0.6f, 0.65f);

    private readonly List<(Vector3 A, Vector3 B)> _colliderSegments = [];
    private readonly List<Vector3> _colliderColors = [];
    private DynamicColoredMesh? _colliderLines;
    private float[] _colliderFloats = [];

    /// <summary>Collider edges drawn in the last frame (0 while Show Colliders is off; tests).</summary>
    internal int LastColliderSegmentCount { get; private set; }

    internal void SetShowColliders(bool on) => _showColliders = on;

    private void RenderColliderOutlinesGl(Matrix4 view, Matrix4 projection)
    {
        LastColliderSegmentCount = 0;
        if (!_showColliders || _workspace is null || _shader is null)
        {
            return;
        }

        _colliderSegments.Clear();
        _colliderColors.Clear();
        IEnumerable<Part> parts = _selection is { SelectedParts.Count: > 0 } selection ? selection.SelectedParts : _workspace.Parts;
        foreach (var part in parts)
        {
            var color = part.IsTrigger ? ColliderTrigger : !part.CanCollide ? ColliderOff : part.Anchored ? ColliderStatic : ColliderMoving;
            var added = ColliderOutline.Append(part, _colliderSegments, MaxColliderSegments);
            for (var i = 0; i < added; i++)
            {
                _colliderColors.Add(color);
            }

            if (_colliderSegments.Count >= MaxColliderSegments)
            {
                break;
            }
        }

        var vertices = _colliderSegments.Count * 2;
        if (vertices == 0)
        {
            return;
        }

        if (_colliderFloats.Length < vertices * DynamicColoredMesh.FloatsPerVertex)
        {
            _colliderFloats = new float[vertices * DynamicColoredMesh.FloatsPerVertex];
        }

        var o = 0;
        for (var i = 0; i < _colliderSegments.Count; i++)
        {
            Put(_colliderFloats, ref o, _colliderSegments[i].A, _colliderColors[i]);
            Put(_colliderFloats, ref o, _colliderSegments[i].B, _colliderColors[i]);
        }

        _colliderLines ??= new DynamicColoredMesh();
        _colliderLines.Update(_colliderFloats, vertices);
        _shader.Use();
        _shader.SetMatrix4("uView", view);
        _shader.SetMatrix4("uProjection", projection);
        _shader.SetMatrix4("uModel", Matrix4.Identity);

        // Over everything (a collider is usually inside or on its object's surface).
        GL.Disable(EnableCap.DepthTest);
        _colliderLines.Draw(PrimitiveType.Lines);
        GL.Enable(EnableCap.DepthTest);
        LastColliderSegmentCount = _colliderSegments.Count;
    }

    private void DisposeColliderOutlines()
    {
        _colliderLines?.Dispose();
        _colliderLines = null;
    }
}
