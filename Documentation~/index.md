# SpatialUI

A small, self-contained module for **world-space UI that follows the wearer and opens panels above
the controls that raise them**. Built for this project's main-menu dock, written to be lifted out
of it.

## Install (UPM)

Package Manager ▸ **Add package from git URL** (or **Add package from disk…** pointing at `package.json`), or add to `Packages/manifest.json`:

```json
"com.ram.spatial-ui": "https://github.com/ramalingamthangamani/Spatial-UI.git#v1.0.0"
```

Or copy the folder into `Assets/`. There is nothing to configure, no manager to place, and no other folder to bring with it.

It depends on `UnityEngine` and nothing else:

- no XR SDK, no Interaction Toolkit, no Meta SDK
- no TextMeshPro, no `UnityEngine.UI` — it moves and fades transforms, it does not draw anything
- no project types, no singletons, no static state
- no asmdef, deliberately (see *Assemblies*)

## What is in it

| Type | What it does |
|---|---|
| `ISpatialSurface` | The contract: `IsShown` + `SetShown(bool, bool instant)`. What a menu talks to. |
| `SpatialPopup` | A reveal: rises into place, grows from ~0.92 and fades in; exact reverse to dismiss. |
| `SpatialPopupAnchor` | Places a popup above the control that opens it — **on demand**, not continuously. |
| `SpatialDockFollower` | Body-locked placement: keeps a surface in front of the wearer, lazily. |
| `SpatialTween` | OutCubic + one coroutine driver. |
| `Editor/SpatialPopupAnchorEditor` | The **Snap To Anchor** button. |

## The three ideas worth knowing before you edit it

**1. Place and appearance are different transforms.** `SpatialPopup` sits on the popup's *root* and
never writes to it — that root is the pose you drag in the scene view, in metres. Everything that
animates lives on the `_body` child, relative to a rest pose captured once. This is what lets a
popup be hand-aligned without an animation reclaiming it on the next open.

**2. Anchoring snaps, it does not constrain.** `SpatialPopupAnchor` writes the transform only when
you press **Snap To Anchor**, or on `Start` if you explicitly tick `_snapOnStart` (off by default).
The placement fields are a repeatable default you can always return to, not a cage. Its rotation is
built from the surface's *right axis* rather than read back from euler angles, so a surface pitched
flat — or past vertical — does not wrap and flip the popup.

**3. Hiding means deactivating, not just fading.** A `CanvasGroup` at alpha 0 stops Unity's
`GraphicRaycaster`. It does **not** stop an interaction toolkit that resolves against colliders —
Meta's Interaction SDK is the case this was written against, and it consults neither the group nor
the raycaster. So `SpatialPopup` switches its body off once it has finished fading out. Keep that
if you port it anywhere with a collider-based pointer.

## Assemblies

No `.asmdef`, on purpose. The host project this came from allows exactly one, and an assembly
definition is not what makes a folder portable — no outward dependencies is. Add one if your
project already uses them; nothing here will object.

## Duplication you will notice

`SpatialTween` re-implements OutCubic, which the host project also has in two other places. That is
the price of the module having no outward dependencies, and it is a much smaller price than a
dependency that has to be untangled at every reuse. If a third curve is ever needed here, that is
the moment to reach for a real tweening library instead.
