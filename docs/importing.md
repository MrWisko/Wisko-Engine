# Importing assets

| Asset | Formats | Goes to |
|---|---|---|
| 3D models, with materials, skeletons and animations | glTF (`.gltf`, `.glb`), FBX (`.fbx`), OBJ (`.obj`) | `Assets/Models/<name>/` |
| Textures | PNG, JPEG, TGA, BMP | `Assets/Textures/` |
| Sounds | WAV, OGG Vorbis, MP3 | `Assets/Sounds/` |

## Models

Use **Add Meshes > Import Model…** and pick the file. Wisko copies it, and the files it needs, into the project and
places one instance where the view looks. Images inside glTF/GLB files are imported with it. glTF/GLB gives the most faithful results; animated and rigged models are
covered in [Animation](animation.md).

Model import uses the Open Asset Import Library, which needs Microsoft's Visual C++ runtime. The installer provides it
when Windows lacks it; if it is still missing (for example in a copied Wisko folder), Wisko says so and nothing is added.

A model is drawn as imported. To make it take part in physics, give it a collider (see [Physics](physics.md)).

## Textures and sounds

Textures are chosen with the Browse button in a Part's material settings (see [Graphics](graphics.md#textures)).
Sounds are managed in the Audio panel and played from Lua (see [Audio](audio.md)).

## Reusing assets across projects

Your workspace has `Models`, `Textures`, `Audio`, `Scripts` and `Animations` folders for assets you reuse (add files
with Explorer or with **Add Files…** in the editor's Workspace Library). Using one in a project copies it into that
project, so every project stays complete on its own and exports without missing files. See
[Workspaces and projects](workspaces-and-projects.md).

## Only open files you trust

Model and image files are decoded by third-party libraries. Import files only from sources you trust (see
[SECURITY.md](../SECURITY.md)).
