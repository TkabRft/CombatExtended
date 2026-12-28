# Melee stat displays

code-synced: 2026-12-28

Status: implemented.

## Integrated revision and scope

The fork integrates upstream [PR #4358](https://github.com/CombatExtended-Continued/CombatExtended/pull/4358), revision `677b84df0a26c05bb602e325365d6d52a8e18cf6`, in runtime merge commit `22a8b25d2`. The merge includes display corrections and regression coverage. The actual melee combat implementation and balance remain unchanged.

`Patches/Core/Stats/Stats.xml` assigns CE's damage-average worker to both pawn `MeleeDPS` and weapon `MeleeWeapon_AverageDPS`. Weapon DPS and average penetration appear in the Weapon category, after the damage entry. Existing stat identifiers are preserved.

## Damage and sustained DPS

`StatWorker_MeleeDamageBase.GetDamageReports` provides the attack data used by the damage and DPS workers. Pawn requests use their updated available melee verbs without terrain tools, with selection weights obtained for a null target. Single-weapon and weapon-def requests use `VerbUtility.GetAllVerbProperties`, including the verb giver supplied by an implant's installation recipe when applicable. The game API adjusts weapon damage, cooldown, and selection weight for the wielder, material, and weapon instance.

- Equipped attacks use the existing CE skill-dependent damage variation. Their unarmed bonus is not added.
- Natural attacks use fixed adjusted damage plus the pawn's enabled `UnarmedDamage` bonus. Weapon variation is not applied to these attacks.
- Pawns without a melee skill use fixed damage. Uninstalled implant previews also have no weapon variation or pawn bonus.
- Sustained DPS is weighted expected damage divided by weighted cooldown, multiplied by the wielder's melee hit chance once. It is not the weighted average of individual attacks' DPS ratios.

The explanation shows each attack's damage variation only when its damage actually varies, its average damage, cooldown, individual DPS, and normalized selection chance. This allows weapon and natural attacks to appear together without a misleading shared variation header. The hit-chance explanation follows the attack entries.

These are untargeted ordinary-attack estimates, before enemy armor and target-dependent defenses. They do not predict critical attacks or measured damage against a particular opponent.

## Custom Weapons Expanded

Custom Weapons Expanded (CWE) 0.10.6 supplies the melee tools of an individual modular weapon. Fitting a bayonet can replace barrel strikes with blade and point attacks. Damage ranges, sustained DPS, penetration and their explanations use the selected tools for that request. Another weapon with the same definition keeps its own attacks.

The CWE patch `Patch_CE_ModuleToolStats` resolves `CE_Utility.GetThingDefTools(ThingDef)` by name and creates a delegate returning `List<Tool>`. Keep one internal static method with this signature. Removing it breaks initialization of the CWE compatibility assembly. Restoring the method alone leaves the transpiler without access to the weapon request.

Each target below must contain exactly one direct lookup in its own method body. Keep the targets as instance methods with `StatRequest` as their first argument. CWE loads argument 1 and replaces the lookup with `ToolsFor(ThingDef, StatRequest)`. Moving it into a helper, iterator or lambda prevents CWE from finding it.

| Worker | Methods | Lookup |
| --- | --- | --- |
| `StatWorker_MeleeDamageAverage` | `ShouldShowFor`, `GetValueUnfinalized`, `GetExplanationUnfinalized` | Call `CE_Utility.GetThingDefTools` |
| `StatWorker_MeleeArmorPenetration` | `ShouldShowFor`, `GetExplanationUnfinalized`, `GetFinalDisplayValue` | Call `CE_Utility.GetThingDefTools` |
| `StatWorker_MeleeDamage` | `GetExplanationUnfinalized`, `GetFinalDisplayValue` | Read `ThingDef.tools` |

The two `ShouldShowFor` overrides give CWE distinct targets. They preserve the base visibility decision and can also show an enabled weapon stat when a module supplies a melee tool absent from the definition. A copied list of the original tools or a new ranged-only attachment cannot enable a hidden row.

CWE obtains `CompEquippable.Tools` for weapons with dynamic traits and uses the CE delegate as its fallback. CE combines the selected tools with the weapon's independent verbs, then filters for melee attacks. An empty selection keeps removed attacks out of the report. Only a missing instance-specific attack sequence selects the existing definition or implant path. Pawn reports still use the pawn's available verbs. CE stores no per-definition module state and has no assembly dependency on CWE or Customize Weapon Framework.

## Armor penetration

For pawn requests, `StatWorker_MeleeArmorPenetration` averages each available CE melee verb's existing `ArmorPenetrationSharp` and `ArmorPenetrationBlunt` properties using its selection weight. The worker does not reapply skill, material, or other multipliers to those final values. This intentionally preserves the combat implementation's current skill-level convention.

Single-weapon previews calculate penetration from the tool's CE penetration, the current combat skill multiplier, the verb's damage-factor multiplier, and the weapon's penetration factor. Weapon-def requests resolve the factor through the stat API with the requested material. A missing equipment factor defaults to one before multiplication; it never replaces the entire penetration result with one. Non-CE verbs contribute zero CE penetration without an invalid tool cast.

The breakdown includes selection chance and relevant multipliers. Zero sharp penetration is labeled with its existing unit and has no multiplication chain. The same simplification applies to zero blunt penetration.

## Robustness and presentation

Implant lookup skips recipes without an added hediff and hediffs without a verb giver. Tool and verb lists are normalized independently, so a provider can contain only verbs or only tools. Lookup continues past empty or ranged-only providers and selects the first provider that supplies melee attacks.

Display-only arithmetic and provider selection live in `Utilities/MeleeStatMath.cs`. Invalid or nonpositive selection weights and cooldowns are excluded from damage reports. Empty or unusable attack sets produce zero DPS and no attack rows; empty damage ranges are blank rather than exposing a sentinel value. Penetration ignores nonfinite results and returns zero when no usable weighted results remain.

“Adjusted for weapon” appears only for a weapon whose adjusted damage differs from its base damage. Natural attacks and implants do not label pawn-derived changes as weapon adjustments. Tool/maneuver labels, units, and explanation text use existing localization facilities; existing translation keys are unchanged.

The public `StatWorker_MeleeDamageBase.GetAdjustedDamage(ToolCE, Thing)` method and the protected `GetDamageReports(StatRequest)` entry point remain available to existing callers. CE adds no Harmony hooks, dependencies, settings or save-data migrations.

## Validation

- The solution build passed against the RimWorld 1.7 references with the existing dependency pins.
- All 33 `Tests.MeleeStatTests` cases passed. They cover weighted damage and penetration, cooldown and hit chance, implant providers, tool replacement and removal, visibility, independent weapon inputs, and mixed tool types.
- Static inspection against CWE 0.10.6 confirmed the delegate signature and all eight distinct targets in the compiled and packaged CE assemblies. Each lookup feeds the visibility check or the attack list used by the report.
- `Tests.LoadFoldersXmlTests` passed for the source and packaged layouts. Package XML, required assemblies, load paths, metadata and file hashes passed validation.

The standalone tests link production display helpers and use test inputs in place of RimWorld objects. Static inspection checks the compiled lookup sites. Applying the transpiler and inspecting the resulting stat cards require a live game.

## Remaining manual acceptance

With CWE enabled, check for the successful CWE compatibility initialization message and the absence of `Patch_CE_ModuleToolStats` exceptions and `No tool lookup found` warnings. Check underbarrel ammunition and bipod initialization as well.

Compare two identical supported rifles. Fit the Underbarrel Knife (`CWE_Trait_Knife`) to one rifle. Verify that blade and point attacks appear and replaced barrel and muzzle attacks disappear in the detailed breakdown. Compare the damage, DPS and penetration summaries with their explanations. Check the second rifle, equip the modified rifle, remove the knife and verify the original values return. Repeat after a save reload. Check ordinary weapon previews with CWE and its framework disabled.

Inspect pawn and weapon stat screens for unarmed humans at low and high melee skill, ordinary weapons and mixed weapon/natural attacks, different materials and qualities, installed and uninstalled melee implants, animals, and mechanoids. Check final values, tool-selection percentages, zero sharp penetration, and suppression of redundant adjustment/variation lines. Include a verb-only implant provider when an appropriate mod is available.

Confirm the vanilla stat patch operations apply without errors, and verify that a save reload preserves the same stat-screen behavior. These checks remain manual; compilation and helper tests are not in-game acceptance.
