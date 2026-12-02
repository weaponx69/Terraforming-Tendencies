# Close-up ground baseline (locked)

**Intent:** Keep the camp-pad / close-zoom Mars surface that shipped with the Nov 2026 main-game pass — crisp DEM relief, dust detail, no emergency mip blur when the player is building.

## Authoritative data

| Key | Locked value | Asset |
|-----|----------------|-------|
| Resource path | `Planet 1 - Easy` | `Assets/Resources/Planet 1 - Easy.asset` |
| Mesh grid | 176 × 176 | `MapWidth` / `MapHeight` |
| Vertical span | **54** world units | `HeightAmplitude` |
| Dust UV scale | **32** | `DetailTiling` |
| Baked mesh | on, revision **≥ 1** | `UseAuthoritativeBakedMesh`, `BakedGeometryRevision` |
| Maps | DEM + albedo + normal required | `Heightmap`, `AlbedoMap`, `NormalMap` |

Rebake workflow (geometry only): `BakePlanetSurfaceMenu` — bump `BakedGeometryRevision` on config **and** `PlanetGenerator.SceneBakedGeometryRevision`.

## Runtime guards

- `MainGamePlanetSurfaceBaseline` — logs **error** on main-game boot if config drifts.
- `MainGameGroundVisualTuning.LockCloseupGroundQuality` — when camera zoom ≤ `PlaytestMinZoom × 1.25`:
  - never `ApplyEmergencySoftening` (no global mip skip, no disabled aniso)
  - minimum tuning level 1; boost aniso/detail when FPS allows
  - recover from emergency (`level == -2`) while still in close band

Perf may still lower quality at **far** zoom or when the player zooms **out** — not on the close-up build view.

## Agent / review checklist

Do **not** without explicit owner art pass:

- Lower `HeightAmplitude`, `DetailTiling`, or grid below baseline
- Turn off baked mesh or strip detail/normal maps
- Re-enable emergency ground blur for close camera in MainGame
- Raise `globalTextureMipmapLimit` during close zoom

**Related:** `MainGameGroundVisualTuning.cs`, `MainGamePlanetSurfaceBaseline.cs`, milestone `docs/plans/2026-11-27-game-base-milestone.md`.