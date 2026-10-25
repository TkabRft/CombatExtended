# Beam graphics at map edges

code-synced: 2026-10-25

Status: implemented.

## Cause and correction

A reported beam repeater shot attempted to spawn a `BeamGraphic` at `(-1, 0, 124)`. The stack trace reaches `LaserBeamCE.SpawnBeam` through the raycast path.

`LaserBeamCE.SpawnBeam` chooses the projectile origin as the graphic's map cell when that origin is in the camera view; otherwise it chooses the supplied beam endpoint. Camera visibility does not establish map bounds. An endpoint outside the map, or an origin outside the map but inside the camera rectangle, could therefore be passed directly to `GenSpawn.Spawn`. Shield reflections also use this method.

The selected cell's X and Z coordinates are now clamped to the map's valid cell range before spawning the graphic. The beam's supplied world endpoints are unchanged, so its direction, length, and drawing matrix retain their existing calculations. Damage, raycasting, suppression, and impact calculations are unchanged.

`LaserBeamGraphicCE.SpawnSetup` registers decoration motes at the graphic's valid `Position` instead of converting the potentially out-of-bounds world origin into a second spawn cell. Their exact visual positions and velocities retain their existing calculations.

This correction is separate from the arithmetic guards described in [Beam injury calculation safety](Beam-injury-safety.md). It addresses the reported graphics spawn error, not an established cause of invalid injury severity.

## Validation

- The prescribed solution build passed against the existing frozen references.
- The existing source load-layout test passed: one passed, zero failed.
- Diff review confirmed that both graphic registration coordinates are clamped before spawning, and decoration registration uses the resulting graphic position. Supplied visual endpoints and damage calculations are unchanged.

Compilation and source review do not replace in-game acceptance. No game was launched for validation.

## Saves, compatibility, and manual acceptance

No defs, identifiers, public signatures, save fields, settings, localization, dependency versions, or Harmony hooks changed. Existing saves need no migration, and third-party support status is unchanged.

Fire a beam repeater toward and beyond each map edge, including shots with the shooter off camera and with the camera extending past an edge. Confirm that beams remain visible and that the log contains no out-of-bounds `BeamGraphic` spawn errors. Exercise shield reflections and decorated laser projectiles separately, including a muzzle just beyond the boundary. Check an ordinary shot away from the edges for unchanged appearance.

The player wiki is unchanged under this fork's Combat Extended documentation policy; this page owns the runtime behavior and validation notes.
