namespace Wisko.Engine.World;

/// <summary>
/// The collision shape physics gives a Part. <see cref="Default"/> keeps the behaviour of earlier
/// versions: a primitive collides as the shape it is drawn as, and an imported model is not simulated at all.
/// </summary>
public enum ColliderShape
{
    /// <summary>A primitive: its own shape. An imported model: none (not simulated, as before Wisko 1.0.0).</summary>
    Default,

    /// <summary>The Part's box (a model's bounds).</summary>
    Box,

    /// <summary>A sphere inside the box: diameter = the smallest side.</summary>
    Sphere,

    /// <summary>An upright capsule (along the Part's Y): diameter = the smaller of X and Z, height = Y.</summary>
    Capsule,

    /// <summary>A model: the convex hull of all its vertices (no hollows). A primitive: its own shape.</summary>
    ConvexHull,

    /// <summary>A model: its exact triangles (anchored Parts; a moving one uses Compound). A primitive: its own shape.</summary>
    Mesh,

    /// <summary>A model: one convex hull per mesh piece, joined (hollows between pieces kept). A primitive: its own shape.</summary>
    Compound,

    /// <summary>
    /// A model: Mesh when anchored (exact, for scenery and buildings), Compound when it moves (Convex Hull past 64
    /// pieces). A primitive: its own shape.
    /// </summary>
    Auto
}
