using Wisko.Engine.Editor;
using Wisko.Engine.Gameplay;
using Wisko.Engine.Graphics;
using Wisko.Engine.Math;
using Wisko.Engine.Physics;
using Wisko.Engine.Rendering.Universal;
using Wisko.Engine.UI;
using Wisko.Engine.World;

namespace Wisko.Engine.Rendering;

/// <summary>
/// Shared materials (Assets/Materials/*.material.json) and particle effects (Assets/Effects/*.particles.json),
/// the Environment &amp; Graphics panel's Particles tab (ToolBench ▸ Particles), and the Edit Mode particle preview of the
/// selected objects. A Part using a shared asset keeps a link and its own copy of the values; an edit of a linked Part
/// changes the asset, and every other Part using it follows (one undo step covers them all). Assets are written by Save
/// Project, never by Don't Save.
/// </summary>
public sealed partial class Renderer
{
    private const int MaxPreviewEmitters = 16;

    private readonly ParticleSystem _previewParticles = new();
    private readonly Dictionary<Part, (ParticleEmitter Emitter, ParticleEffect Effect)> _previewEmitters = new(ReferenceEqualityComparer.Instance);
    private double _previewClock = double.NaN;

    // A drag's Parts to record: the edited ones and the other users of their shared assets.
    private Part[]? _sheetDragRecord;

    internal SharedAssetLibrary<SurfaceMaterial> SharedMaterialLibrary { get; } = SharedMaterials.CreateLibrary();

    internal SharedAssetLibrary<ParticleEffect> EffectLibrary { get; } = ParticleEffect.CreateLibrary();

    /// <summary>Particles shown by the Edit Mode preview now (tests).</summary>
    internal int PreviewParticleCount => _previewParticles.TotalCount;

    internal int PreviewEmitterCount => _previewEmitters.Count;

    /// <summary>A project opened (or a new world, null): its shared assets, and linked Parts take their current values.</summary>
    internal void LoadSharedAssets(string? projectRoot)
    {
        SharedMaterialLibrary.Load(projectRoot);
        EffectLibrary.Load(projectRoot);
        foreach (var problem in SharedMaterialLibrary.LoadProblems.Concat(EffectLibrary.LoadProblems))
        {
            Console.WriteLine($"[Assets] Not loaded: {problem}");
        }

        if (_workspace is { } workspace)
        {
            var materials = SharedMaterials.Sync(workspace.Parts, SharedMaterialLibrary).Count;
            var effects = SyncEffects(workspace.Parts).Count;
            if (materials + effects > 0)
            {
                Console.WriteLine($"[Assets] {materials} object(s) took their shared material's values, {effects} their effect's");
            }
        }

        if (SharedMaterialLibrary.Count + EffectLibrary.Count > 0)
        {
            Console.WriteLine($"[Assets] {SharedMaterialLibrary.Count} shared material(s), {EffectLibrary.Count} particle effect(s)");
        }

        _playMode.EffectResolver = path => EffectLibrary.Get(path);
        _playMode.SharedMaterialSource = () => [.. SharedMaterialLibrary.Paths.Select(p => (p, SharedMaterialLibrary.Get(p)!))];
        ClearParticlePreview();
    }

    /// <summary>The shared assets as they are now (part of the project's unsaved-changes state).</summary>
    internal string SharedAssetsState() => SharedMaterialLibrary.ToJson() + "\n" + EffectLibrary.ToJson();

    /// <summary>Save Project: the shared assets that changed (new ones only when something uses them).</summary>
    internal bool TrySaveSharedAssets(string projectRoot, out string? error)
    {
        IReadOnlyList<Part> parts = _workspace?.Parts ?? [];
        return SharedMaterialLibrary.TrySave(projectRoot,
                path => parts.Any(p => p.MaterialLinks?.Any(l => string.Equals(l.Path, path, StringComparison.OrdinalIgnoreCase)) == true), out error)
            && EffectLibrary.TrySave(projectRoot, path => parts.Any(p => string.Equals(p.Particles?.EffectAsset, path, StringComparison.OrdinalIgnoreCase)), out error);
    }

    private List<Part> SyncEffects(IEnumerable<Part> parts)
    {
        var changed = new List<Part>();
        foreach (var part in parts)
        {
            if (part.Particles is { EffectAsset: { } path } particles && EffectLibrary.Get(path) is { } shared && particles.Effect != shared)
            {
                part.Particles = particles with { Effect = shared };
                changed.Add(part);
            }
        }

        return changed;
    }

    // Undo / redo: the libraries take the linked Parts' values back (one step covered every user, so they agree).
    private void AdoptSharedAssets()
    {
        if (_workspace is null)
        {
            return;
        }

        SharedMaterials.Adopt(_workspace.Parts, SharedMaterialLibrary);
        foreach (var part in _workspace.Parts)
        {
            if (part.Particles is { EffectAsset: { } path } particles && EffectLibrary.Contains(path))
            {
                EffectLibrary.Set(path, particles.Effect);
            }
        }
    }

    // The Parts an edit of these Parts also changes through their shared assets (the material slot shown, the effect).
    private Part[] WithSharedPeers(Part[] parts)
    {
        if (_workspace is null)
        {
            return parts;
        }

        var materialPaths = parts.Select(p => SharedMaterials.LinkAt(p, p.Model is null ? 0 : _materialIndex)).OfType<string>()
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var effectPaths = parts.Select(p => p.Particles?.EffectAsset).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (materialPaths.Count == 0 && effectPaths.Count == 0)
        {
            return parts;
        }

        var all = new List<Part>(parts);
        var known = new HashSet<Part>(parts, ReferenceEqualityComparer.Instance);
        foreach (var part in _workspace.Parts)
        {
            if (!known.Contains(part)
                && (part.MaterialLinks?.Any(l => materialPaths.Contains(l.Path)) == true || part.Particles?.EffectAsset is { } e && effectPaths.Contains(e)))
            {
                all.Add(part);
            }
        }

        return [.. all];
    }

    // After an edit of these Parts: their shared assets take the new values and every other user follows.
    private void PushSharedAssets(Part[] edited)
    {
        if (_workspace is null)
        {
            return;
        }

        bool materials = false, effects = false;
        foreach (var part in edited)
        {
            var index = part.Model is null ? 0 : _materialIndex;
            if (SharedMaterials.LinkAt(part, index) is { } path && SharedMaterialLibrary.Contains(path) && SharedMaterials.MaterialAt(part, index) is { } material)
            {
                SharedMaterialLibrary.Set(path, material);
                materials = true;
            }

            if (part.Particles is { EffectAsset: { } effectPath } particles && EffectLibrary.Contains(effectPath))
            {
                EffectLibrary.Set(effectPath, particles.Effect);
                effects = true;
            }
        }

        if (materials)
        {
            SharedMaterials.Sync(_workspace.Parts, SharedMaterialLibrary);
        }

        if (effects)
        {
            SyncEffects(_workspace.Parts);
        }
    }

    // ------------------------------------------------------------------------------------------- shared materials

    private (IReadOnlyList<string>? Names, int Selected, int Users) SharedMaterialInfo(Part part)
    {
        if (ProjectRoot is null && SharedMaterialLibrary.Count == 0)
        {
            return (null, -1, 0);
        }

        var path = SharedMaterials.LinkAt(part, part.Model is null ? 0 : _materialIndex);
        var selected = path is null ? -1 : SharedMaterialLibrary.Paths.ToList().FindIndex(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        var users = path is null ? 0 : _workspace?.Parts.Count(p => p.MaterialLinks?.Any(l => string.Equals(l.Path, path, StringComparison.OrdinalIgnoreCase)) == true) ?? 0;
        return (SharedMaterialLibrary.Names, selected, users);
    }

    // "m.shared" (choose a shared material or none) and "m.sharedAction" (save as shared / unlink). True when handled.
    private bool HandleSharedMaterialHit(SheetRow row, SheetHit hit, Part[] parts)
    {
        if (row.Key is not ("m.shared" or "m.sharedAction") || parts.Length == 0)
        {
            return false;
        }

        var first = parts[0];
        var linked = SharedMaterials.LinkAt(first, first.Model is null ? 0 : _materialIndex);
        if (row.Key == "m.shared")
        {
            var paths = SharedMaterialLibrary.Paths;
            var current = linked is null ? 0 : paths.ToList().FindIndex(p => string.Equals(p, linked, StringComparison.OrdinalIgnoreCase)) + 1;
            var chosen = MaterialSheet.Step(hit.Part, hit.Index, current, paths.Count + 1) - 1;
            var path = chosen < 0 ? null : paths[chosen];
            ChangeParts(path is null ? "Unlink Shared Material" : $"Use Shared Material {SharedMaterialLibrary.NameOf(path)}", parts, () => LinkMaterials(parts, path));
            return true;
        }

        if (linked is not null)
        {
            ChangeParts("Unlink Shared Material", parts, () => LinkMaterials(parts, null));
            return true;
        }

        if (ProjectRoot is null)
        {
            _toast.Show("Save the project first: shared materials are files in it.", 5f);
            return true;
        }

        var index = first.Model is null ? 0 : _materialIndex;
        var material = SharedMaterials.MaterialAt(first, index)
            ?? (first.Model?.Asset is { } asset ? MaterialResolver.ImportedAsSurface(asset, index, ProjectRoot) : SurfaceMaterial.Default);
        var newPath = SharedMaterialLibrary.NewPath(first.Name + (first.Model is null ? string.Empty : " Material"));
        SharedMaterialLibrary.Set(newPath, material);
        ChangeParts($"Save as Shared Material {SharedMaterialLibrary.NameOf(newPath)}", parts, () => LinkMaterials(parts, newPath));
        _toast.Show($"Shared material \"{SharedMaterialLibrary.NameOf(newPath)}\" ({newPath}); written when the project is saved.", 6f);
        return true;
    }

    // Links each Part's shown slot to the shared material (copying its values in), or unlinks it (keeping its values).
    private bool LinkMaterials(Part[] parts, string? path)
    {
        var changed = false;
        foreach (var part in parts)
        {
            var index = part.Model is null ? 0 : _materialIndex;
            var links = SharedMaterials.WithLink(part.MaterialLinks, index, path);
            if (!(links ?? []).SequenceEqual(part.MaterialLinks ?? []))
            {
                part.MaterialLinks = links;
                changed = true;
            }

            if (path is not null && SharedMaterialLibrary.Get(path) is { } shared)
            {
                changed |= SharedMaterials.SetMaterialAt(part, index, shared);
            }
        }

        return changed;
    }

    // ------------------------------------------------------------------------------------------- the Particles tab

    private (ParticleSheetTarget? Target, Part[] Parts) ParticleTarget()
    {
        var selected = _selection?.SelectedParts ?? [];
        if (selected.Count == 0)
        {
            return (null, []);
        }

        var parts = selected.ToArray();
        var first = parts.FirstOrDefault(p => p.Particles is not null) ?? parts[0];
        var label = parts.Length == 1 ? first.Name : $"{parts.Length} objects";
        var asset = first.Particles?.EffectAsset;
        var selectedIndex = asset is null ? -1 : EffectLibrary.Paths.ToList().FindIndex(p => string.Equals(p, asset, StringComparison.OrdinalIgnoreCase));
        var users = asset is null ? 0 : _workspace?.Parts.Count(p => string.Equals(p.Particles?.EffectAsset, asset, StringComparison.OrdinalIgnoreCase)) ?? 0;
        return (new ParticleSheetTarget(label, first.Particles, EffectLibrary.Names, selectedIndex, users), parts);
    }

    private void HandleParticleHit(SheetRow row, SheetHit hit)
    {
        var (target, parts) = ParticleTarget();
        if (target is null || parts.Length == 0)
        {
            return;
        }

        var key = row.Key;
        switch (hit.Part)
        {
            case SheetHitPart.Slider when ParticleSheet.IsSlider(key):
                StartPartsDrag(row, parts.Where(p => p.Particles is not null).ToArray(), hit.Fraction);
                return;
            case SheetHitPart.Browse when key == "p.texture":
                if (ProjectRoot is null)
                {
                    _toast.Show("Save the project first: textures are copied into it.", 5f);
                    return;
                }

                if (TextureRequested?.Invoke() is { } path)
                {
                    ChangeParts("Particle Texture", parts, () => EditParticles(parts, e => (e with { Texture = path }).Sanitized()));
                }

                return;
            case SheetHitPart.Clear when key == "p.texture":
                ChangeParts("Particle Texture", parts, () => EditParticles(parts, e => e with { Texture = null }));
                return;
        }

        switch (key)
        {
            case "p.add":
            {
                var effect = ParticleSheet.AddChoice(MaterialSheet.Step(hit.Part, hit.Index, 0, ParticleSheet.AddOptions.Length));
                ChangeParts("Add Particles", parts, () => SetParticles(parts, p => p ?? new PartParticles { Effect = effect }));
                return;
            }

            case "p.asset":
            {
                var paths = EffectLibrary.Paths;
                var chosen = MaterialSheet.Step(hit.Part, hit.Index, target.EffectSelected + 1, paths.Count + 1) - 1;
                var path = chosen < 0 ? null : paths[chosen];
                if (path is null && target.Particles is null)
                {
                    return;
                }

                ChangeParts(path is null ? "Unlink Effect" : $"Use Effect {EffectLibrary.NameOf(path)}", parts, () => LinkEffects(parts, path));
                return;
            }

            case "p.assetAction" when target.Particles is { } shown:
                if (shown.EffectAsset is not null)
                {
                    ChangeParts("Unlink Effect", parts, () => LinkEffects(parts, null));
                    return;
                }

                if (ProjectRoot is null)
                {
                    _toast.Show("Save the project first: effect assets are files in it.", 5f);
                    return;
                }

                var newPath = EffectLibrary.NewPath(parts[0].Name + " Effect");
                EffectLibrary.Set(newPath, shown.Effect);
                ChangeParts($"Save as Effect {EffectLibrary.NameOf(newPath)}", parts, () => LinkEffects(parts, newPath));
                _toast.Show($"Effect \"{EffectLibrary.NameOf(newPath)}\" ({newPath}); written when the project is saved.", 6f);
                return;

            case "p.actions":
                if (hit.Index == 0)
                {
                    BurstPreview(parts);
                    return;
                }

                ChangeParts("Remove Particles", parts, () => SetParticles(parts, _ => null));
                return;
        }

        if (target.Particles is not null && ParticleSheet.Click(target.Particles, key, hit.Part, hit.Index) is not null)
        {
            ChangeParts(row.Label, parts, () => SetParticles(parts, p => p is null ? null : ParticleSheet.Click(p, key, hit.Part, hit.Index) ?? p));
        }
    }

    private static bool SetParticles(Part[] parts, Func<PartParticles?, PartParticles?> change)
    {
        var changed = false;
        foreach (var part in parts)
        {
            var next = change(part.Particles)?.Sanitized();
            if (!Equals(next, part.Particles))
            {
                part.Particles = next;
                changed = true;
            }
        }

        return changed;
    }

    private static bool EditParticles(Part[] parts, Func<ParticleEffect, ParticleEffect> change) =>
        SetParticles(parts, p => p is null ? null : p with { Effect = change(p.Effect) });

    // Links the Parts' particles to an effect asset (copying it in; a Part without particles gets them), or unlinks them.
    private bool LinkEffects(Part[] parts, string? path) =>
        SetParticles(parts, p => path is null
            ? p is null ? null : p with { EffectAsset = null }
            : (p ?? new PartParticles()) with { EffectAsset = path, Effect = EffectLibrary.Get(path) ?? p?.Effect ?? ParticleEffect.Default });

    // A slider drag over Parts (materials and particles alike): one undo step for the edited Parts and their shared peers.
    private void StartPartsDrag(SheetRow row, Part[] parts, float fraction)
    {
        if (parts.Length == 0)
        {
            return;
        }

        SyncSheetHsv();
        _sheetDrag = row;
        _sheetDragParts = parts;
        _sheetDragRecord = WithSharedPeers(parts);
        _sheetDragBefore = _sheetDragRecord.Select(PartSnapshot.FromPart).ToArray();
        ApplySheetDrag(row, fraction);
    }

    private static string ParticleColorLabel(string key) => key == "p.endColor" ? "Particle End Color" : "Particle Color";

    // ------------------------------------------------------------------------------------------- Edit Mode preview

    // The selected objects' particles, live in Edit Mode (Universal renderer): settings follow edits at once.
    private bool StepParticlePreview(Vector3 eye)
    {
        var selected = _playMode.IsPlaying || _selection is null ? [] : _selection.SelectedParts;
        foreach (var part in _previewEmitters.Keys.Where(p => p.Particles is null || !selected.Contains(p)).ToList())
        {
            _previewParticles.Destroy(_previewEmitters[part].Emitter);
            _previewEmitters.Remove(part);
        }

        foreach (var part in selected)
        {
            if (part.Particles is not { } particles)
            {
                continue;
            }

            if (!_previewEmitters.TryGetValue(part, out var entry) || entry.Emitter.Destroyed)
            {
                if (_previewEmitters.Count >= MaxPreviewEmitters || _previewParticles.Create() is not { } made)
                {
                    continue;
                }

                entry = (made, null!);
            }

            if (!ReferenceEquals(entry.Effect, particles.Effect))
            {
                particles.Effect.ApplyTo(entry.Emitter);
                entry = (entry.Emitter, particles.Effect);
            }

            entry.Emitter.Position = part.Position;
            entry.Emitter.Enabled = true;
            _previewEmitters[part] = entry;
        }

        var now = _editorClock;
        var seconds = double.IsNaN(_previewClock) ? 0d : global::System.Math.Clamp(now - _previewClock, 0d, 0.1d);
        _previewClock = now;
        if (_previewEmitters.Count == 0)
        {
            return _previewParticles.TotalCount > 0;
        }

        _previewParticles.Step((float)seconds, PhysicsSettings.Default.Gravity, eye);
        return true;
    }

    private void ClearParticlePreview()
    {
        if (_previewEmitters.Count == 0 && _previewParticles.TotalCount == 0)
        {
            return;
        }

        foreach (var (emitter, _) in _previewEmitters.Values)
        {
            _previewParticles.Destroy(emitter);
        }

        _previewEmitters.Clear();
        _previewClock = double.NaN;
    }

    private void BurstPreview(Part[] parts)
    {
        foreach (var part in parts)
        {
            if (_previewEmitters.TryGetValue(part, out var entry) && !entry.Emitter.Destroyed)
            {
                entry.Emitter.Burst(global::System.Math.Max(10, (int)(entry.Emitter.Rate * 0.5f)), _camera.Position, _previewParticles.Room);
            }
        }
    }
}
