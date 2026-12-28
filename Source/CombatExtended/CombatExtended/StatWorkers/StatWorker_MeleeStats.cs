using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using CombatExtended.Utilities;

namespace CombatExtended;

public class StatWorker_MeleeStats : StatWorker
{
    public override bool IsDisabledFor(Thing thing)
    {
        return thing?.def?.building?.IsTurret ?? base.IsDisabledFor(thing);
    }

    public override bool ShouldShowFor(StatRequest req)
    {
        if (base.ShouldShowFor(req))
        {
            return true;
        }

        // Show melee stats for artificial body parts that add melee tools.
        return stat.category == StatCategoryDefOf.Weapon &&
               req.Def is ThingDef { isTechHediff: true } thingDef && AllMeleeVerbPropsWithSource(thingDef).Any();
    }

    // Only weapon instances can supply module tools. Pawns, implants and def previews
    // keep their own verb sources, including verb-only implant providers.
    private protected static ThingDef WeaponForToolLookup(StatRequest req) =>
        req.HasThing && req.Thing is not Pawn && req.Def is ThingDef { IsWeapon: true, isTechHediff: false } weapon
            ? weapon : null;

    private protected bool CanShowModuleStats(StatRequest req) =>
        stat.category == StatCategoryDefOf.Weapon && !IsDisabledFor(req.Thing);

    private protected static bool HasModuleMeleeAttack(ThingDef weapon, List<Tool> tools) =>
        tools is { Count: > 0 } && MeleeStatMath.HasAddedTool(weapon.tools,
            MeleeVerbProps(weapon.Verbs, tools).Select(vps => vps.tool));

    /// <summary>
    /// Get all melee verbs provided by a given weapon or tech hediff (e.g. artificial body part).
    /// </summary>
    /// <param name="thingDef">The def to fetch verbs for.</param>
    /// <returns>Available melee VerbProperties + Tool + Maneuver combinations for the given def.</returns>
    protected IEnumerable<VerbUtility.VerbPropertiesWithSource> AllMeleeVerbPropsWithSource(ThingDef thingDef)
    {
        // For tech hediffs like artificial body parts, lookup whether they add any verbs when installed
        // and return them if so.
        if (thingDef.isTechHediff)
        {
            return MeleeStatMath.FirstMeleeProvider(
                DefDatabase<RecipeDef>.AllDefsListForReading
                    .Where(recipe => recipe.IsIngredient(thingDef))
                    .Select(recipe => recipe.addsHediff?.CompProps<HediffCompProperties_VerbGiver>()),
                props => MeleeVerbProps(props.verbs, props.tools));
        }

        return MeleeVerbProps(thingDef.Verbs, thingDef.tools);
    }

    private protected static IEnumerable<VerbUtility.VerbPropertiesWithSource> MeleeVerbProps(List<VerbProperties> verbs, List<Tool> tools) =>
        MeleeStatMath.MeleeAttacks(verbs, tools,
            static (nativeVerbs, selectedTools) => VerbUtility.GetAllVerbProperties(nativeVerbs, selectedTools),
            static vps => vps.verbProps?.IsMeleeAttack == true);

    /// <summary>
    /// Get the selection weight fir a single VerbProperties + Tool combination of a weapon,
    /// adjusted according to the wielder's (if any) stats/capacities and multipliers from the weapon's stuff.
    ///
    /// Note that this is only correct for calculating weights for a single weapon, since a pawn will likely
    /// have "natural" melee verbs provided by body parts, which may influence final weighting.
    /// </summary>
    /// <param name="vps">Verb data (VerbProperties + Tool + Maneuver)</param>
    /// <param name="pawn">The wielder of the weapon, or null if the stat request is for an unwielded weapon.</param>
    /// <param name="req">Stat request for a weapon or weapon def</param>
    /// <returns>Selection weight adjusted for the wielder and weapon.</returns>

    protected float AdjustedMeleeSelectionWeight(VerbUtility.VerbPropertiesWithSource vps, Pawn pawn, StatRequest req)
    {
        return req.HasThing ?
            vps.verbProps.AdjustedMeleeSelectionWeight(vps.tool, pawn, req.Thing, hediffCompSource: null, comesFromPawnNativeVerbs: false) :
            vps.verbProps.AdjustedMeleeSelectionWeight(vps.tool, pawn, req.Def as ThingDef, req.StuffDef, hediffCompSource: null, comesFromPawnNativeVerbs: false);
    }

    protected Pawn GetCurrentWielder(StatRequest req) => req.Thing as Pawn ?? (req.Thing?.ParentHolder as Pawn_EquipmentTracker)?.pawn;

    protected static string MeleeToolLabel(Tool tool, ManeuverDef maneuver)
    {
        var label = tool?.label ?? "Tool".Translate().ToString();
        return maneuver == null ? label : label + " (" + maneuver.LabelCap + ")";
    }
}
