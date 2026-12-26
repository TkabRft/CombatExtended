# Upstream integration

code-synced: 2026-12-26

## Integrated revision

Merge `1479fddfc` on `TkabRftPatches` joins fork revision `09d019209` and [upstream Development at 458928e3c](https://github.com/CombatExtended-Continued/CombatExtended/commit/458928e3c73f836417a5876a9e6c8fce71dcbc52). It incorporates 254 upstream commits since `979aed6f0`. Combat Extended 17.8.0.0 targets RimWorld 1.7 and keeps package ID `CETeam.CombatExtended`.

## Build and compatibility

The solution targets .NET 10 and RimWorld 1.7.5041. It uses upstream's Harmony 3.0.0-rc.11 and project-specific Publicizer versions, including 2.3.2 for the main assembly. A single `TargetFramework` makes the framework available when NuGet imports Publicizer's build properties. The standalone test executable uses linked production sources and local game and Harmony doubles. It excludes the shared game and Harmony references to avoid conflicting type definitions.

Both Vanilla Gravship Expanded chapters have conditional assemblies. Chapter 2 also references Chapter 1. Upstream disabled the Multiplayer project pending a compatible reference. The load rule remains, but neither the adapter nor its API DLL ships in this build. Treat Multiplayer as unsupported for this revision despite its entry in [SupportedThirdPartyMods.md](../SupportedThirdPartyMods.md).

## Runtime integration

- The fork keeps its [tracking, retargeting and accuracy model](Targeting-and-accuracy.md). Standard and Save Our Ship 2 instant shots pass the firing verb's effective range to `ProjectileCE.RayCast`. The estimate uses the same range selection, including the base-range fallback. Overrides must account for the new optional trailing `effectiveRange` parameter.
- [Bipod modifiers and previews](Bipod-modifiers.md) retain the fork's baseline calculation. Deploying applies the deployed bonuses once. Retracting restores the undeployed penalties. The fork also retains its [subsequent-shot logic](Subsequent-shot-rebalance.md), [melee stat displays](Melee-stat-displays.md), [lighting recovery](Tactical-lighting-safety.md), [siege builder checks](Siege-builder-safety.md), [armor handling](Zero-armor-apparel.md), and [beam injury](Beam-injury-safety.md) and [graphics](Beam-graphics-safety.md) guards.
- Rimsenal Core keeps the fork's weapon balance and 25 mm grenade cost. The hybrid and modular rifle patches replace the launcher component for either `CompProperties_EquippableAbility` or `CompProperties_EquippableAbilityReloadable`. Upstream's separate multi-rifle changes remain in effect.
- The new `vanillaCombatPower` setting defaults to false. Enabling it skips the conditional CE combat-power replacements. Parry counters persist `parries` and `timeoutTick` under the existing collection keys. Projectiles retain `launcherFaction` for hostility checks when the launcher is gone. Existing fork save and settings keys are unchanged.

## Existing saves

Impact Weaponry Reloaded replaces the old Impact Weaponry integration. The old sniper ammunition set, item, projectile and recipe IDs are absent (`AmmoSet_ImpactShellsSniper`, `Ammo_ImpactShellsSniper`, `Bullet_ImpactShellsSniper`, `MakeAmmo_ImpactShellsSniper`). Save Our Ship 2 now uses its shuttle projectile definitions in place of `Bullet_Shuttle_Plasma_CE` and `Bullet_Shuttle_Laser_CE`. Saves referencing these six removed definitions may report missing references. There is no automatic migration for them.

## Validation and playtesting

The solution built successfully. All 290 standalone cases passed with the pending warmup ownership changes present. Those local changes are separate from the merge commit. All 252 changed XML files parsed successfully, the merged English keys were unique, and the load-layout test passed on both the source and packaged trees. The two Rimsenal selectors each matched a single launcher in the available rifle definitions and in a fixture using the updated component name.

In-game acceptance remains open. Check a fresh 1.7 colony and a copy of an existing save, including saved parry state and projectiles with missing launchers. Exercise pawn and turret warmups, modified-range shots, bipod deployment, moving targets, Rimsenal launchers, SOS2 shuttles and both Gravship chapters with their corresponding mods active. Offline tests cannot confirm live Harmony patch application or external mod compatibility.

Earlier integration notes for players remain in [Upstream updates](../wiki/Upstream-updates.md).
