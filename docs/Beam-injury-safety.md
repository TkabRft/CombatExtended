# Beam injury calculation safety

code-synced: 2026-10-25

Status: implemented.

## Report and scope

A RimWorld 1.6 beam repeater hit was reported to produce a torso bruise with `NaN` severity alongside a destroyed chest. The target wore a cloth bowler hat, cloth sneakers, and a bison wool military uniform. The event occurred once. The exact combat sequence has not been reproduced in-game, and the report does not establish that every beam hit, or the graser, takes the same failing path.

Source inspection identified two independent invalid arithmetic cases in the shared injury calculations. Both are now guarded. The correction does not change beam damage definitions, penetration stats, ammunition, firing behavior, or armor balance for ordinary valid hits.

## Deflection conversion

`ArmorUtilityCE.GetDeflectDamageInfo` converts sharp damage to blunt trauma. Its penetration multiplier divided remaining sharp penetration by original sharp penetration; partial penetration also divided by original damage. Zero original penetration could therefore produce `0 / 0`, which propagated through the projectile's blunt penetration and cube-root damage calculation as `NaN`.

`Odyssey/Defs/Ammo_BeamRepeater.xml` defines the standard and mechanoid laser projectiles with base damage 12 and 8 respectively. Neither specifies penetration, and their CE parent definitions leave those values at zero. If these projectiles enter sharp deflection conversion, zero penetration is a concrete hazardous input. This observation alone does not prove which loaded damage definition or conversion path was active in the reported game.

`Utilities.ArmorDeflection.PenetrationMultiplier` now returns zero when original penetration or damage is nonpositive or nonfinite, and when the calculated multiplier is negative or nonfinite. The existing formula is retained for valid inputs. A zero-penetration projectile consequently contributes no blunt penetration through this conversion instead of generating an invalid injury amount.

## Damage through soft outer parts

`CE_Utility.DamageOutsideSquishy` adds an injury to the parent of an external body part tagged `OutsideSquishy` when the hit destroys that part. Its severity formula is:

```text
totalDamage - partHealth * partHealth / totalDamage
```

When both damage and recorded part health are zero, the former health comparison allowed the calculation to proceed. The resulting `NaN` also bypassed the minimum-severity comparison and reached injury finalization. This is another plausible route to the reported parent-part injury; whether the reported chest had the required tag is not established.

`Utilities.InjurySpillover.TryGetSeverity` now rejects nonpositive or nonfinite damage, negative or nonfinite recorded health, and nonfinite calculated severity before a parent injury is created. Hits that do not destroy the outer part still produce no spillover. Valid destructive hits keep the existing formula and minimum severity of 1, including positive damage against a part with zero recorded health.

## Validation

- The prescribed solution build passed against the existing frozen references.
- 32 focused checks passed: 14 deflection cases, 17 spillover cases, and the existing source load-layout test. Regression coverage includes zero penetration at both repeater damage values, full and partial deflection, zero damage against zero recorded health, nonfinite inputs, ordinary destructive hits, and valid hits before and after a blocked hit.
- The runtime patch uses the tested arithmetic helpers directly. No new game API, Harmony hook, dependency, or public signature was introduced.

The guards are proven for these arithmetic inputs. They do not establish that the original in-game event has been reproduced or that all causes of nonfinite injury severity are eliminated.

## Saves, compatibility, and manual acceptance

No identifiers, save fields, settings, translations, or third-party support status changed. Existing saves need no migration. Injuries already saved with invalid severity are not repaired by this change.

On RimWorld 1.6, repeat beam repeater combat against a pawn wearing comparable cloth/wool clothing, with the same anatomy and combat mods. Include a fresh target, repeated hits after an outer part is destroyed, blocked hits, and save/reload. Check the health panel and combat log for finite injury values. Exercise the graser separately because its reported behavior has not been reproduced. No game was launched for automated validation.

The player wiki is unchanged under this fork's Combat Extended documentation policy; this page owns the report, runtime behavior, and validation notes.
