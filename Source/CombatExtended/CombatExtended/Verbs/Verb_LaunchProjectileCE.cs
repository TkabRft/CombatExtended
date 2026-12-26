using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

using RimWorld;
using Verse;
using Verse.AI;
using Verse.Grammar;
using UnityEngine;
using CombatExtended.AI;
using System.Net.Mail;
using CombatExtended.Utilities;
using RimWorld.Planet;

namespace CombatExtended;

public partial class Verb_LaunchProjectileCE : Verb
{

    #region Fields

    // Targeting factors
    private float estimatedTargDist = -1;
    private float rangeErrorSample;
    private readonly BurstTrackingState burstTracking = new BurstTrackingState();
    private bool heldBurstLine;
    protected int numShotsFired = 0;                  // Stores how many shots were fired for purposes of recoil

    // Angle in Vector2(degrees, radians)        
    protected Vector2 newTargetLoc = new Vector2(0, 0);
    protected Vector2 sourceLoc = new Vector2(0, 0);

    protected float shotAngle = 0f;   // Shot angle off the ground in radians.
    protected float shotRotation = 0f;    // Angle rotation towards target.
    protected float distance = 10f;

    public CompCharges compCharges = null;
    public CompAmmoUser compAmmo = null;

    public CompFireModes compFireModes = null;
    public CompChangeableProjectile compChangeable = null;
    public CompApparelReloadable compReloadable = null;
    protected int multiBarrelIndex;

    private float rotationDegrees = 0f;
    private float angleRadians = 0f;

    //private int lastTauntTick;

    private bool shootingAtDowned = false;
    private LocalTargetInfo lastTarget = null;
    protected IntVec3 lastTargetPos = IntVec3.Invalid;
    protected Vector3 lastExactPos = Vector3.negativeInfinity;

    protected float lastShotAngle;
    protected float lastShotRotation;
    protected float lastRecoilDeg;
    protected float? storedShotReduction = null;
    internal readonly SubsequentShotState subsequentShotState = new SubsequentShotState();
    private float pendingShotRecoil;
    protected ShootLine? lastShootLine;
    protected bool repeating = false;
    protected bool doRetarget = true;
    private bool didRetarget = false;

    #endregion

    #region Properties

    public VerbPropertiesCE VerbPropsCE => verbProps as VerbPropertiesCE;
    public ProjectilePropertiesCE projectilePropsCE => Projectile.projectile as ProjectilePropertiesCE;
    public MultiBarrelExtension multiBarrelExt => EquipmentSource?.def.GetModExtension<MultiBarrelExtension>();

    // Returns either the pawn aiming the weapon or in case of turret guns the turret operator or null if neither exists        
    public Pawn ShooterPawn => CasterPawn ?? CE_Utility.TryGetTurretOperator(caster);
    public Thing Shooter => ShooterPawn ?? caster;

    public override int ShotsPerBurst
    {
        get
        {
            float shotsPerBurst = base.ShotsPerBurst;
            if (VerbPropsCE.useEquipmentStatValues && EquipmentSource != null)
            {
                float modified = EquipmentSource.GetStatValue(CE_StatDefOf.BurstShotCount);
                if (modified > 0)
                {
                    shotsPerBurst = modified;
                }
            }
            return (int)shotsPerBurst;
        }
    }

    public CompCharges CompCharges
    {
        get
        {
            if (compCharges == null && EquipmentSource != null)
            {
                compCharges = EquipmentSource.TryGetComp<CompCharges>();
            }
            return compCharges;
        }
    }
    protected float ShotSpeed => ShotSpeedFor(holdAdaptiveSolution
        ? new LocalTargetInfo(new Vector3((float)burstControl.LastPosition.X, 0, (float)burstControl.LastPosition.Z).ToIntVec3())
        : currentTarget);

    private float ShotSpeedFor(LocalTargetInfo target)
    {
        if (CompCharges != null && CompCharges.GetChargeBracket((target.Cell - caster.Position).LengthHorizontal,
            ShotHeight, projectilePropsCE.GravityPerWidth, out var bracket)) return bracket.x;
        return Projectile.projectile.speed;
    }
    public virtual float ShotHeight => (new CollisionVertical(caster)).shotHeight;
    private Vector3 ShotSource
    {
        get
        {
            var casterPos = caster.DrawPos;
            return new Vector3(casterPos.x, ShotHeight, casterPos.z);
        }
    }

    public bool isTurretMannable = false;

    public float ShootingAccuracy
    {
        get
        {

            return CasterShootingAccuracyValue(Shooter);
        }

    }
    public float AimingAccuracy => Shooter.GetStatValue(CE_StatDefOf.AimingAccuracy);
    public float SightsEfficiency => EquipmentSource?.GetStatValue(CE_StatDefOf.SightsEfficiency) ?? 1f;
    public virtual float SwayAmplitude => AccuracyMath.HandlingSway(ShootingAccuracy) * (EquipmentSource?.GetStatValue(CE_StatDefOf.SwayFactor) ?? 1f);

    public virtual CompAmmoUser CompAmmo => compAmmo ??= EquipmentSource?.TryGetComp<CompAmmoUser>();

    public override float EffectiveRange => Mathf.Max(0, base.EffectiveRange * (1f + (base.EquipmentSource?.GetStatValue(StatDefOf.RangedWeapon_RangeMultiplier) - 1f ?? 0f) + (projectilePropsCE?.effectiveRangeMultiplier - 1f ?? 0f)) + (projectilePropsCE?.effectiveRangeOffset ?? 0f));

    public virtual ThingDef Projectile
    {
        get
        {
            if (CompChangeable != null && CompChangeable.Loaded)
            {
                return CompChangeable.Projectile;
            }
            return VerbPropsCE.defaultProjectile;
        }
    }

    public CompChangeableProjectile CompChangeable
    {
        get
        {
            if (compChangeable == null && EquipmentSource != null)
            {
                compChangeable = EquipmentSource.TryGetComp<CompChangeableProjectile>();
            }
            return compChangeable;
        }
    }

    public virtual CompFireModes CompFireModes
    {
        get
        {
            if (compFireModes == null && EquipmentSource != null)
            {
                compFireModes = EquipmentSource.TryGetComp<CompFireModes>();
            }
            return compFireModes;
        }
    }

    public CompApparelReloadable CompReloadable
    {
        get
        {
            if (compReloadable == null && EquipmentSource != null)
            {
                compReloadable = EquipmentSource.TryGetComp<CompApparelReloadable>();
            }
            return compReloadable;
        }
    }

    public WeaponPlatform WeaponPlatform => EquipmentSource as WeaponPlatform;

    public float RecoilAmount
    {
        get
        {
            float recoil = Mathf.Max(0, VerbPropsCE.recoilAmount * (1f + (EquipmentSource?.GetStatValue(CE_StatDefOf.CE_RangedWeapon_RecoilMultiplier) - 1f ?? 0f) + (projectilePropsCE?.recoilMultiplier - 1f ?? 0f)) + (projectilePropsCE?.recoilOffset ?? 0f));
            if (VerbPropsCE.useEquipmentStatValues && EquipmentSource != null)
            {
                float modified = EquipmentSource.GetStatValue(CE_StatDefOf.Recoil);
                if (modified > 0)
                {
                    recoil = modified;
                }
            }
            return recoil;
        }
    }

    private LightingTracker _lightingTracker = null;
    protected LightingTracker LightingTracker
    {
        get
        {
            if (_lightingTracker == null || _lightingTracker.map == null || _lightingTracker.map.Index < 0 || _lightingTracker.map != caster.Map)
            {
                _lightingTracker = caster.Map.GetLightingTracker();
            }
            return _lightingTracker;
        }
    }

    public bool MidBurst => numShotsFired > 0;
    // Preserve the extension point and the original policy for specialized/non-pawn verbs.
    protected virtual bool LockRotationAndAngle => heldBurstLine || (!UsesBurstTracking && !didRetarget && MidBurst);
    protected bool UsesBurstTracking => ShooterPawn != null && this is Verb_ShootCE
        && this is not Verb_ShootMortarCE && this is not VerbCIWS && !projectilePropsCE.flyOverhead;
    internal double TrackingSpeed => BurstTrackingState.Speed(ShootingAccuracy,
        EquipmentSource?.GetStatValue(StatDefOf.Mass) ?? 4f,
        ShooterPawn?.GetStatValue(CE_StatDefOf.CarryWeight) ?? 40f);

    public override float WarmupTime => Mathf.Max(0, base.WarmupTime * (1f + (base.EquipmentSource?.GetStatValue(StatDefOf.RangedWeapon_WarmupMultiplier) - 1f ?? 0f) + (projectilePropsCE?.warmupMultiplier - 1f ?? 0f)) + (projectilePropsCE?.warmupOffset ?? 0f));

    public override TargetingParameters targetParams
    {
        get
        {
            if (projectilePropsCE?.targetParams != null)
            {
                return projectilePropsCE.targetParams;
            }

            return verbProps.targetParams;
        }
    }

    public virtual bool ShouldSpawnAimingSound => true;

    #endregion

    #region Methods

    public override void Reset()
    {
        base.Reset();
        resetRetarget();
    }

    protected void resetRetarget()
    {
        ResetAdaptiveBurst();
        burstTracking.Reset();
        heldBurstLine = false;
        shootingAtDowned = false;
        lastTarget = null;
        lastTargetPos = IntVec3.Invalid;
        lastShootLine = null;
        repeating = false;
        storedShotReduction = null;
        lastRecoilDeg = 0;
        subsequentShotState.Reset();
        pendingShotRecoil = 0;
        didRetarget = false;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look<bool>(ref this.shootingAtDowned, "shootingAtDowned", false, false);
        Scribe_TargetInfo.Look(ref this.lastTarget, "lastTarget");
        Scribe_Values.Look<IntVec3>(ref this.lastTargetPos, "lastTargetPos", IntVec3.Invalid, false);
        Scribe_Values.Look<bool>(ref this.repeating, "repeating", false, false);
        Scribe_Values.Look<float>(ref this.lastShotAngle, "lastShotAngle", 0f, false);
        Scribe_Values.Look<float>(ref this.lastShotRotation, "lastShotRotation", 0f, false);
        Scribe_Values.Look<float>(ref this.lastRecoilDeg, "lastRecoilDeg", 0f, false);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            ResetAdaptiveBurst(true);
            stoppedBurstTarget = null;
            burstTracking.Reset();
            heldBurstLine = false;
            // Keep the loaded stance/turret warmup, but rebuild transient burst history.
            repeating = false;
            storedShotReduction = null;
            lastRecoilDeg = 0;
            pendingShotRecoil = 0;
            subsequentShotState.Reset();
        }
    }

    public override bool Available()
    {
        // This part copied from vanilla Verb_LaunchProjectile
        if (!base.Available())
        {
            return false;
        }

        if (CasterIsPawn)
        {
            if (CasterPawn.Faction != Faction.OfPlayer
                && CasterPawn.mindState.MeleeThreatStillThreat
                && !this.verbProps.ai_ProjectileLaunchingIgnoresMeleeThreats
                && CasterPawn.mindState.meleeThreat.Position.AdjacentTo8WayOrInside(CasterPawn.Position))
            {
                return false;
            }
        }
        return Projectile != null && !VerbPropsCE.disallowedProjectileDefs.Contains(Projectile);
    }

    /// <summary>
    /// Gets caster's weapon handling based on if it's a pawn or a turret
    /// </summary>
    /// <param name="caster">What thing is equipping the projectile launcher</param>
    private float CasterShootingAccuracyValue(Thing caster) => // ShootingAccuracy was split into ShootingAccuracyPawn and ShootingAccuracyTurret
    (caster as Pawn != null) ? caster.GetStatValue(StatDefOf.ShootingAccuracyPawn) : caster.GetStatValue(StatDefOf.ShootingAccuracyTurret);

    /// <summary>
    /// Resets current burst shot count and estimated distance at beginning of the burst
    /// </summary>
    public override void WarmupComplete()
    {
        lastTarget = null;
        if (ShooterPawn != null && ShooterPawn.pather == null)
        {
            return; //Pawn has started a jump pack animation, or otherwise became despawned temporarily
        }
        // attack shooting expression
        if ((ShooterPawn?.Spawned ?? false) && currentTarget.Thing is Pawn && Rand.Chance(0.25f))
        {
            var tauntThrower = (TauntThrower)ShooterPawn.Map.GetComponent(typeof(TauntThrower));
            tauntThrower?.TryThrowTaunt(CE_RulePackDefOf.AttackMote, ShooterPawn);
        }

        numShotsFired = 0;
        ResetAdaptiveBurst(reconstructBurstControl);
        isTurretMannable = Caster.TryGetComp<CompMannable>() != null;
        burstTracking.Reset();
        heldBurstLine = false;
        base.WarmupComplete();
        Find.BattleLog.Add(
            new BattleLogEntry_RangedFire(
                Shooter,
                (!currentTarget.HasThing) ? null : currentTarget.Thing,
                (EquipmentSource == null) ? null : EquipmentSource.def,
                Projectile,
                VerbPropsCE.burstShotCount > 1)
        );
    }

    public virtual float GetTargetHeight(LocalTargetInfo target, Thing cover, bool roofed, Vector3 targetLoc)
    {
        float targetHeight = 0f;

        var coverRange = new CollisionVertical(cover).HeightRange;   //Get " " cover, assume it is the edifice

        // Projectiles with flyOverhead target the surface in front of the target
        if (Projectile.projectile.flyOverhead)
        {
            targetHeight = coverRange.max;
        }
        else
        {
            var victimVert = new CollisionVertical(target.Thing);
            var targetRange = victimVert.HeightRange;   //Get lower and upper heights of the target
            if (targetRange.min < coverRange.max)   //Some part of the target is hidden behind some cover
            {
                // - It is possible for targetRange.max < coverRange.max, technically, in which case the shooter will never hit until the cover is gone.
                // - This should be checked for in LoS -NIA
                targetRange.min = coverRange.max;

                // Target fully hidden, shift aim upwards if we're doing suppressive fire
                if (targetRange.max <= coverRange.max && (CompFireModes?.CurrentAimMode == AimMode.SuppressFire || VerbPropsCE.ignorePartialLoSBlocker))
                {
                    targetRange.max = coverRange.max * 2;
                }
            }
            else if (target.Thing is Pawn Victim)
            {
                targetRange.min = victimVert.BottomHeight;
                targetRange.max = victimVert.MiddleHeight;

                bool AppropiateAimMode = CompFireModes?.CurrentAimMode != AimMode.SuppressFire;

                bool IsAccurate = (ShootingAccuracy >= 2.45f) | (Caster.TryGetComp<CompMannable>() != null);


                if (IsAccurate)
                {
                    if (((CasterPawn?.Faction ?? Caster.Faction) == Faction.OfPlayer) &&
                            (CompFireModes?.targetMode != TargettingMode.automatic))
                    {
                        if (AppropiateAimMode)
                        {
                            if (CompFireModes?.targetMode == TargettingMode.head)
                            {
                                // Aim upper thoraxic to head
                                targetRange.min = victimVert.MiddleHeight;
                                targetRange.max = victimVert.Max;
                            }
                            else if (CompFireModes?.targetMode == TargettingMode.legs)
                            {
                                // Aim legs to lower abdomen
                                targetRange.min = victimVert.Min;
                                targetRange.max = victimVert.BottomHeight;
                            }
                            else
                            {
                                // Aim center mass
                                targetRange.min = victimVert.BottomHeight;
                                targetRange.max = victimVert.MiddleHeight;
                            }
                        }
                    }
                    else
                    {
                        if ((Victim?.kindDef?.RaceProps?.Humanlike ?? false))
                        {
                            if (AppropiateAimMode)
                            {
                                #region Finding highest protection apparel on legs, head and torso

                                Func<Apparel, float> funcArmor = x => (x?.GetStatValue(StatDefOf.ArmorRating_Sharp) ?? 0.1f);

                                var Torso = Victim.health.hediffSet.GetNotMissingParts().Where(X => X.IsCorePart).First();

                                var TorsoArmors = (Victim?.apparel?.WornApparel?.FindAll(F => F.def.apparel.CoversBodyPart(Torso)) ?? null);

                                Apparel TorsoArmor = TorsoArmors.MaxByWithFallback(funcArmor);

                                var Head = Victim.health.hediffSet.GetNotMissingParts().Where(X => X.def.defName == "Head").FirstOrFallback(Torso);

                                var Helmets = (Victim?.apparel?.WornApparel?.FindAll(F => F.def.apparel.CoversBodyPart(Head)) ?? null);

                                Apparel Helmet = Helmets.MaxByWithFallback(funcArmor);

                                var Leg = Victim.health.hediffSet.GetNotMissingParts().Where(X => X.def.defName == "Leg").FirstOrFallback(Torso);

                                var LegArmors = (Victim?.apparel?.WornApparel?.FindAll(F => F.def.apparel.CoversBodyPart(Leg)) ?? null);

                                Apparel LegArmor = LegArmors.MaxByWithFallback(funcArmor);
                                #endregion

                                #region checks for whether the pawn can penetrate armor, which armor is stronger, etc

                                var TargetedBodyPartArmor = TorsoArmor;

                                bool flagTorsoArmor = ((TorsoArmor?.GetStatValue(StatDefOf.ArmorRating_Sharp) ?? 0.1f) >= (Helmet?.GetStatValue(StatDefOf.ArmorRating_Sharp) ?? 0f));

                                bool flag2 = (projectilePropsCE.armorPenetrationSharp >= (TorsoArmor?.GetStatValue(StatDefOf.ArmorRating_Sharp) ?? 0.1f));
                                //Headshots do too little damage too often, so if the pawn can penetrate torso armor, they should aim at it
                                if ((flagTorsoArmor && !flag2))
                                {
                                    TargetedBodyPartArmor = Helmet;
                                }
                                //Leg armor is artificially increased in calculation so pawns will prefer headshots over leg shots even with medium strength helmets
                                bool flag3 = (TargetedBodyPartArmor?.GetStatValue(StatDefOf.ArmorRating_Sharp) ?? 0f) >= ((LegArmor?.GetStatValue(StatDefOf.ArmorRating_Sharp) ?? 0f) + 4f);

                                //bool for whether the pawn can penetrate helmet
                                bool flag4 = (projectilePropsCE.armorPenetrationSharp >= (Helmet?.GetStatValue(StatDefOf.ArmorRating_Sharp) ?? 0.1f));

                                //if the pawn can penetrate the helmet or torso armor there's no need to aim for legs
                                if (flag3 && (!flag4) && (!flag2))
                                {
                                    TargetedBodyPartArmor = LegArmor;
                                }
                                #endregion


                                #region choose shot height based on TargetedBodyPartArmor
                                if (TargetedBodyPartArmor == Helmet)
                                {
                                    targetRange.min = victimVert.MiddleHeight;
                                    targetRange.max = victimVert.Max;
                                }
                                else if (TargetedBodyPartArmor == LegArmor)
                                {
                                    targetRange.min = victimVert.Min;
                                    targetRange.max = victimVert.BottomHeight;
                                }
                                #endregion


                            }
                            else // Shooting at non-humanlike, go for headshots
                            {
                                targetRange.min = victimVert.MiddleHeight;
                                targetRange.max = victimVert.Max;
                            }
                        }

                    }

                }


            }

            targetHeight = targetRange.Average;
            if (projectilePropsCE != null)
            {
                targetHeight += projectilePropsCE.aimHeightOffset;
            }
            if (targetHeight > CollisionVertical.WallCollisionHeight && roofed)
            {
                targetHeight = CollisionVertical.WallCollisionHeight;
            }
        }
        return targetHeight;
    }

    public void ShiftTarget(ShiftVecReport report, bool calculateMechanicalOnly = false, bool isInstant = false)
    {
        ShiftTarget(report, report.target.Thing?.TrueCenter() ?? report.target.Cell.ToVector3Shifted(), out _, calculateMechanicalOnly, isInstant);
    }

    /// <summary>
    /// Shifts the original target position in accordance with target leading, range estimation and weather/lighting effects
    /// </summary>
    public virtual void ShiftTarget(ShiftVecReport report, Vector3 v, out float targetHeight, bool calculateMechanicalOnly = false, bool isInstant = false)
    {
        targetHeight = 0f;
        if (!calculateMechanicalOnly)
        {
            Vector3 u = caster.TrueCenter();
            sourceLoc.Set(u.x, u.z);

            if (numShotsFired == 0)
            {
                // On first shot of burst do a range estimate
                if (UsesBurstTracking) rangeErrorSample = Rand.Range(-1f, 1f);
                else estimatedTargDist = report.GetRandDist();
            }

            if (UsesBurstTracking)
                estimatedTargDist = Mathf.Max(0.001f, report.shotDist + rangeErrorSample * report.distShift);


            // v is already the pawn's DrawPos, lean included. adding the lean again here is how we
            // spent a whole afternoon cheerfully aiming at nothing.
            newTargetLoc.Set(v.x, v.z);

            if (Controller.settings.DebugDrawInterceptChecks)
            {
                var rt = report.target;
                Log.Message($"[CE-Debug] aim: base=({v.x:F2},{v.z:F2}) targetThing={rt.Thing?.LabelShort ?? "<none>"} targetPawn={report.targetPawn?.LabelShort ?? "<none>"} cell={rt.Cell} thingPos={(rt.Thing != null ? rt.Thing.Position.ToString() : "-")} thingDraw={(rt.Thing != null ? rt.Thing.DrawPos.ToString("F2") : "-")}");
            }

            // ----------------------------------- STEP 1: Actual location + Shift for visibility

            // Visibility error remains independent of the clean tracked direction.
            Vector2 circular = report.GetRandCircularVec();
            Vector2 cleanLead = isInstant ? Vector2.zero : report.GetLeadVec(0f);
            Vector2 noisyLead = isInstant ? Vector2.zero : report.GetRandLeadVec();
            ShotVector shifted = ShotGeometry.OffsetTarget(new ShotVector(sourceLoc.x, 0, sourceLoc.y),
                new ShotVector(v.x, 0, v.z), estimatedTargDist,
                new ShotVector(circular.x, 0, circular.y), new ShotVector(noisyLead.x, 0, noisyLead.y));
            newTargetLoc.Set((float)shifted.X, (float)shifted.Z);

            // ----------------------------------- STEP 3: Recoil, Skewing, Skill checks, Cover calculations

            rotationDegrees = 0f;
            angleRadians = 0f;

            GetSwayVec(ref rotationDegrees, ref angleRadians);
            GetRecoilVec(ref rotationDegrees, ref angleRadians);

            // Height difference calculations for ShotAngle

            report.targetHeight = targetHeight = holdAdaptiveSolution ? (float)burstControl.Height
                : GetTargetHeight(report.target, report.cover, report.roofed, v);
            if (holdAdaptiveSolution)
                burstControl.AdvanceHeldTracking(burstTracking, Find.TickManager.TicksGame);

            if (!LockRotationAndAngle || holdAdaptiveSolution)
            {
                float noisyAngle = ShotAngle(u.WithY(ShotHeight), newTargetLoc.ToVector3().WithY(targetHeight));
                float noisyRotation = ShotRotation(newTargetLoc.ToVector3());
                if (UsesBurstTracking)
                {
                    Vector3 cleanTarget = new Vector3(v.x + cleanLead.x, targetHeight, v.z + cleanLead.y);
                    float cleanAngle = ShotAngle(u.WithY(ShotHeight), cleanTarget);
                    float cleanRotation = ShotRotation(cleanTarget);
                    if (!holdAdaptiveSolution)
                        burstTracking.Advance(cleanRotation, cleanAngle * Mathf.Rad2Deg,
                            Find.TickManager.TicksGame, TrackingSpeed, Controller.settings.LimitTrackingSpeed);
                    lastShotRotation = (float)(burstTracking.Rotation + BurstTrackingState.Delta(cleanRotation, noisyRotation));
                    lastShotAngle = (float)(burstTracking.Elevation * Mathf.Deg2Rad + noisyAngle - cleanAngle);
                }
                else
                {
                    lastShotAngle = noisyAngle;
                    lastShotRotation = noisyRotation;
                }
            }
            angleRadians += lastShotAngle;
            RecordAdaptiveSolution(v, targetHeight);
        }

        // ----------------------------------- STEP 4: Mechanical variation

        // Get shotvariation, in angle Vector2 RADIANS.
        Vector2 spreadVec = (projectilePropsCE.isInstant && projectilePropsCE.damageFalloff) ? new Vector2(0, 0) : report.GetRandSpreadVec();
        // ----------------------------------- STEP 5: Finalization

        shotRotation = (lastShotRotation + rotationDegrees + spreadVec.x) % 360;
        shotAngle = angleRadians + spreadVec.y * Mathf.Deg2Rad;
        distance = (newTargetLoc - sourceLoc).magnitude;
        sourceLoc += IncrementBarrelCount();
    }

    /// <summary>
    /// Add 1 to multi barrel index then returns the barrel offset.
    /// </summary>
    protected Vector2 IncrementBarrelCount()
    {
        multiBarrelIndex++;
        return multiBarrelExt?.GetOffsetFor(multiBarrelIndex).RotatedBy(shotRotation) ?? Vector2.zero;
    }
    protected float ShotAngle(Vector3 targetPos)
    {
        return ShotAngle(caster.TrueCenter().WithY(ShotHeight), targetPos);
    }
    /// <summary>
    /// Shot angle in radians
    /// </summary>
    /// <param name="source">Source shot, including shot height</param>
    /// <param name="targetPos">Target position, including target height</param>
    /// <returns>angle in radians</returns>
    protected virtual float ShotAngle(Vector3 source, Vector3 targetPos)
    {
        return projectilePropsCE.TrajectoryWorker.ShotAngle(projectilePropsCE, source, targetPos, ShotSpeed);
    }
    protected float ShotRotation(Vector3 targetPos)
    {
        return ShotRotation(Caster.TrueCenter(), targetPos);
    }
    /// <summary>
    /// Rotation in degrees
    /// </summary>
    /// <returns>rotation in degrees</returns>
    protected virtual float ShotRotation(Vector3 source, Vector3 targetPos)
    {
        return projectilePropsCE.TrajectoryWorker.ShotRotation(projectilePropsCE, source, targetPos);
    }
    /// <summary>
    /// Calculates the amount of recoil at a given point in a burst, up to a maximum
    /// </summary>
    /// <param name="rotation">The ref float to have horizontal recoil in degrees added to.</param>
    /// <param name="angle">The ref float to have vertical recoil in radians added to.</param>
    private void GetRecoilVec(ref float rotation, ref float angle)
    {
        var recoil = RecoilAmount;
        float maxX = recoil * 0.5f;
        float minX = -maxX;
        float maxY = recoil;
        float minY = -recoil / 3;

        float recoilMagnitude = AccuracyMath.Recoil(ShootingAccuracy, numShotsFired);
        float nextRecoilMagnitude = AccuracyMath.Recoil(ShootingAccuracy, numShotsFired + 1);

        rotation += recoilMagnitude * Rand.Range(minX, maxX);
        var trd = Rand.Range(minY, maxY);
        angle += recoilMagnitude * Mathf.Deg2Rad * trd;
        // Only record deterministic recoil once the projectile has actually fired.
        pendingShotRecoil = nextRecoilMagnitude * recoil;
    }

    /// <summary>
    /// Calculates current weapon sway based on a parametric function with maximum amplitude depending on shootingAccuracy and scaled by weapon's swayFactor.
    /// </summary>
    /// <param name="rotation">The ref float to have horizontal sway in degrees added to.</param>
    /// <param name="angle">The ref float to have vertical sway in radians added to.</param>
    public void GetSwayVec(ref float rotation, ref float angle)
    {
        float ticks = (float)(Find.TickManager.TicksAbs + Shooter.thingIDNumber);
        rotation += SwayAmplitude * (float)Mathf.Sin(ticks * 0.022f);
        angle += Mathf.Deg2Rad * 0.25f * SwayAmplitude * (float)Mathf.Sin(ticks * 0.0165f);
    }

    public virtual ShiftVecReport ShiftVecReportFor(LocalTargetInfo target)
    {
        return ShiftVecReportFor(target, target.Cell);
    }
    public virtual ShiftVecReport ShiftVecReportFor(LocalTargetInfo target, IntVec3 targetCell)
    {
        ShiftVecReport report = new ShiftVecReport();

        bool ignoreMalusesFlag = EquipmentSource != null && EquipmentSource.TryGetComp(out CompUniqueWeapon comp) && comp.IgnoreAccuracyMaluses;

        report.target = target;
        report.aimingAccuracy = AimingAccuracy;
        report.sightsEfficiency = SightsEfficiency;
        report.blindFiring = ShooterPawn != null && !ShooterPawn.health.capacities.CapableOf(PawnCapacityDefOf.Sight);

        if (ShooterPawn != null && !ShooterPawn.health.capacities.CapableOf(PawnCapacityDefOf.Sight))
        {
            report.sightsEfficiency = 0;
        }
        report.shotDist = UsesBurstTracking && target.Thing is Pawn
            ? (target.Thing.DrawPos - caster.TrueCenter()).MagnitudeHorizontal()
            : (targetCell - caster.Position).LengthHorizontal;
        Vector3 shotOrigin = caster.TrueCenter();
        report.shotSource.Set(shotOrigin.x, shotOrigin.z);
        report.maxRange = EffectiveRange;
        report.lightingShift = CE_Utility.GetLightingShift(Shooter, LightingTracker.CombatGlowAtFor(caster.Position, targetCell));

        if (!ignoreMalusesFlag && (!caster.Position.Roofed(caster.Map) || !targetCell.Roofed(caster.Map)))  //Change to more accurate algorithm?
        {
            report.weatherShift = 1 - caster.Map.weatherManager.CurWeatherAccuracyMultiplier;
        }
        report.shotSpeed = ShotSpeedFor(target);
        report.swayDegrees = SwayAmplitude;
        float spreadmult = projectilePropsCE != null ? projectilePropsCE.spreadMult : 0f;
        report.spreadDegrees = (EquipmentSource?.GetStatValue(CE_StatDefOf.ShotSpread) ?? 0) * spreadmult;
        Thing cover;
        float smokeDensity;
        bool roofed;

        GetHighestCoverAndSmokeForTarget(target, out cover, out smokeDensity, out roofed);
        report.cover = cover;
        report.smokeDensity = ignoreMalusesFlag ? 0 : smokeDensity;
        report.roofed = roofed;

        if (this is Verb_ShootCE && this is not Verb_ShootMortarCE && this is not VerbCIWS && !projectilePropsCE.flyOverhead)
            report.burstEstimate = () => EstimateBurst(target, report);

        return report;
    }

    public virtual ShiftVecReport ShiftVecReportFor(GlobalTargetInfo target)
    {
        if (!target.IsValid || !target.Cell.IsValid || target.Map == null)
        {
            return null;
        }
        ProjectilePropertiesCE properties = (Projectile.projectile as ProjectilePropertiesCE);
        if (properties.shellingProps == null)
        {
            Log.Error($"CE: Tried to ShiftVecReportFor for a global target for a projectile {Projectile.defName} that doesn't have shellingInfo!");
            return null;
        }
        // multiplie by 250 to emulate cells
        int distanceToTarget = Find.WorldGrid.TraversalDistanceBetween(target.Tile, caster.Map.Tile, true, int.MaxValue, true);

        LocalTargetInfo localTarget = new LocalTargetInfo();
        localTarget.cellInt = target.Cell;
        localTarget.thingInt = target.Thing;

        IntVec3 targetCell = target.Cell;
        ShiftVecReport report = new ShiftVecReport();

        report.target = localTarget;
        report.aimingAccuracy = AimingAccuracy;
        report.sightsEfficiency = SightsEfficiency;
        report.shotDist = distanceToTarget * 5;
        report.maxRange = properties.shellingProps.range * 5; // multiplie by 250 to emulate cells                        
        report.shotSpeed = ShotSpeed * 2.5f;
        report.swayDegrees = SwayAmplitude;
        float spreadmult = projectilePropsCE != null ? projectilePropsCE.spreadMult : 0f;
        report.spreadDegrees = (EquipmentSource?.GetStatValue(CE_StatDefOf.ShotSpread) ?? 0) * spreadmult;
        report.cover = null;
        if (target.Map != null)
        {
            report.weatherShift = (1f - target.Map.weatherManager.CurWeatherAccuracyMultiplier) * 1.5f + (1 - caster.Map.weatherManager.CurWeatherAccuracyMultiplier) * 0.5f;
            report.lightingShift = 1f;
            report.smokeDensity = (/*target.Cell.GetGas(target.Map)?.def.gas.accuracyPenalty*/1f/* ?? 0f*/) * 10f;
        }
        else
        {
            report.smokeDensity = 0;
            report.weatherShift = 1f;
            report.lightingShift = 1f;
        }
        return report;
    }

    public float AdjustShotHeight(Thing caster, LocalTargetInfo target, ref float shotHeight)
    {
        /* TODO:  This really should determine how much the shooter needs to rise up for a *good* shot.
           If we're shooting at something tall, we might not need to rise at all, if we're shooting at
           something short, we might need to rise *more* than just above the cover.  This at least handles
           cases where we're below cover, but the taret is taller than the cover */
        GetHighestCoverAndSmokeForTarget(target, out Thing cover, out float smoke, out bool roofed);
        var shooterHeight = CE_Utility.GetBoundsFor(caster).max.y;
        var coverHeight = CE_Utility.GetBoundsFor(cover).max.y;
        var centerOfVisibleTarget = (CE_Utility.GetBoundsFor(target.Thing).max.y - coverHeight) / 2 + coverHeight;
        if (centerOfVisibleTarget > shotHeight)
        {
            if (centerOfVisibleTarget > shooterHeight)
            {
                centerOfVisibleTarget = shooterHeight;
            }
            float distance = target.Thing.Position.DistanceTo(caster.Position);
            // float wobble = Mathf.Atan2(UnityEngine.Random.Range(shotHeight-centerOfVisibleTarget, centerOfVisibleTarget - shotHeight), distance);
            float triangleHeight = centerOfVisibleTarget - shotHeight;
            float wobble = -Mathf.Atan2(triangleHeight, distance);
            // TODO: Add inaccuracy for not standing in as natural a position
            shotHeight = centerOfVisibleTarget;
            return wobble;
        }
        return 0;
    }

    /// <summary>
    /// Checks for cover along the flight path of the bullet, doesn't check for walls or trees, only intended for cover with partial fillPercent
    /// </summary>
    /// <param name="target">The target of which to find cover of</param>
    /// <param name="cover">Output parameter, filled with the highest cover object found</param>
    /// <returns>True if cover was found, false otherwise</returns>
    private bool GetHighestCoverAndSmokeForTarget(LocalTargetInfo target, out Thing cover, out float smokeDensity, out bool roofed)
    {
        Map map = caster.Map;
        Thing targetThing = target.Thing;
        Thing highestCover = null;
        float highestCoverHeight = 0f;
        roofed = false;

        smokeDensity = 0;

        // Iterate through all cells on line of sight and check for cover and smoke
        var cells = GenSightCE.AllPointsOnLineOfSight(target.Cell, caster.Position);
        if (cells.Count < 3)
        {
            cover = null;
            return false;
        }
        bool instant = false;
        if (Projectile.projectile is ProjectilePropertiesCE pprop)
        {
            instant = pprop.isInstant;
        }
        int endCell = instant ? cells.Count : cells.Count / 2;

        for (int i = 0; i < endCell; i++)
        {
            var cell = cells[i];
            if (!cell.InBounds(map))
            {
                continue;
            }
            if (cell.AdjacentTo8Way(caster.Position))
            {
                continue;
            }

            // Check for smoke
            var gas = cell.GetGas(map);
            // TODO 1.4: Figure out how the new hardcoded gas system will work for our smoke and custom gases
            if (cell.AnyGas(map, GasType.BlindSmoke))
            {
                smokeDensity += GasUtility.BlindingGasAccuracyPenalty;
            }
            if (!roofed)
            {
                roofed = map.roofGrid.RoofAt(cell) != null;
            }


            // Check for cover in the second half of LoS
            if (instant || i <= cells.Count / 2)
            {
                Pawn pawn = cell.GetFirstPawn(map);
                Thing newCover = pawn == null ? cell.GetCover(map) : pawn;

                // Cover check, if cell has cover compare collision height and get the highest piece of cover, ignore if cover is the target (e.g. solar panels, crashed ship, etc)
                if (newCover != null
                        && (targetThing == null || !newCover.Equals(targetThing))
                        && newCover.def.Fillage == FillCategory.Partial
                        && !newCover.IsPlant()
                        && newCover is not Building_TrapExplosive)
                {
                    float newCoverHeight = new CollisionVertical(newCover).Max;

                    if (highestCover == null || highestCoverHeight < newCoverHeight)
                    {
                        highestCover = newCover;
                        highestCoverHeight = newCoverHeight;
                    }

                    if (Controller.settings.DebugDrawTargetCoverChecks)
                    {
                        map.debugDrawer.FlashCell(cell, highestCoverHeight, highestCoverHeight.ToString());
                    }
                }
            }
        }
        cover = highestCover;

        //Report success if found cover
        return cover != null;
    }

    /// <summary>
    /// Checks if the shooter can hit the target from a certain position with regards to cover height
    /// </summary>
    /// <param name="root">The position from which to check</param>
    /// <param name="targ">The target to check for line of sight</param>
    /// <returns>True if shooter can hit target from root position, false otherwise</returns>
    public override bool CanHitTargetFrom(IntVec3 root, LocalTargetInfo targ)
    {
        string unused;
        return CanHitTargetFrom(root, targ, out unused);
    }

    public bool CanHitTarget(LocalTargetInfo targ, out string report)
    {
        return CanHitTargetFrom(caster.Position, targ, out report);
    }

    public virtual bool CanHitTargetFrom(IntVec3 root, LocalTargetInfo targ, out string report)
    {
        report = "";
        if (IsStoppedBurstTarget(targ))
        {
            report = "CE_TargetNoLongerActive".Translate();
            return false;
        }
        if (caster is Building_TurretGunCE turret)
        {
            if (turret.targetingWorldMap && turret.globalTargetInfo.IsValid)
            {
                return true;
            }
        }
        if (caster?.Map == null || !targ.Cell.InBounds(caster.Map) || !root.InBounds(caster.Map))
        {
            report = "CE_OutofBounds".Translate();
            return false;
        }
        // Check target self
        if (targ.Thing != null && targ.Thing == caster)
        {
            if (!verbProps.targetParams.canTargetSelf)
            {
                report = "CE_NoSelfTarget".Translate();
                return false;
            }
            return true;
        }
        // Check thick roofs (mortars)
        if (Projectile.projectile.flyOverhead)
        {
            RoofDef roofDef = caster.Map.roofGrid.RoofAt(targ.Cell);
            if (roofDef != null && roofDef.isThickRoof)
            {
                report = "CE_BlockedRoof".Translate();
                return false;
            }
        }
        if (ShooterPawn != null)
        {
            // Check for capable of violence
            if (ShooterPawn.story != null && ShooterPawn.WorkTagIsDisabled(WorkTags.Violent))
            {
                report = "IsIncapableOfViolenceLower".Translate(ShooterPawn.Name.ToStringShort);
                return false;
            }

            // Check for apparel
            bool isTurretOperator = caster.def.building?.IsTurret ?? false;
            if (ShooterPawn.apparel != null)
            {
                List<Apparel> wornApparel = ShooterPawn.apparel.WornApparel;
                foreach (Apparel current in wornApparel)
                {
                    //pawns can use turrets while wearing shield belts, but the shield is disabled for the duration via Harmony patch (see Harmony-ShieldBelt.cs)
                    if (!current.AllowVerbCast(this) && !(current.TryGetComp<CompShield>() != null && isTurretOperator))
                    {
                        report = "CE_BlockedShield".Translate() + current.LabelShort;
                        return false;
                    }
                }
            }
        }
        // Check for line of sight
        ShootLine shootLine;
        if (!TryFindCEShootLineFromTo(root, targ, out shootLine, out _))
        {
            int lengthHorizontalSquared = (root - targ.Cell).LengthHorizontalSquared;
            if (lengthHorizontalSquared > EffectiveRange * EffectiveRange)
            {
                report = "CE_BlockedMaxRange".Translate();
            }
            else if (lengthHorizontalSquared < verbProps.minRange * verbProps.minRange)
            {
                if (verbProps is VerbPropertiesCE vpce)
                {
                    var mric = vpce.minRangeInCover;
                    if ((mric > -1) && lengthHorizontalSquared >= (mric * mric)) // Check if we're in or behind cover
                    {
                        foreach (var ivc in shootLine.Points().Skip(1).SkipLast(1))
                        {
                            Thing cover = ivc.GetFirstPawn(caster.Map) ?? ivc.GetCover(caster.Map);
                            Bounds bounds = CE_Utility.GetBoundsFor(cover);
                            if (bounds.size.y >= vpce.minCoverHeight)
                            {
                                return true;
                            }
                        }
                    }
                }
                report = "CE_BlockedMinRange".Translate();
                return false;
            }
            else
            {
                report = "CE_NoLoS".Translate();
            }
            return false;
        }
        return true;
    }

    protected bool Retarget()
    {
        if (!Controller.settings.MidBurstRetarget || !doRetarget)
        {
            return false;
        }
        doRetarget = false;
        if (currentTarget != lastTarget)
        {
            lastTarget = currentTarget;
            lastTargetPos = currentTarget.Cell;
            shootingAtDowned = currentTarget.Pawn?.Downed ?? true;
            return false;
        }
        if (shootingAtDowned)
        {
            return false;
        }
        if (currentTarget.Pawn == null || currentTarget.Pawn.Downed || !CanHitFromCellIgnoringRange(Caster.Position, currentTarget, out IntVec3 _))
        {
            Pawn newTarget = null;
            Thing caster = Caster;


            foreach (Pawn possibleTarget in Caster.Position.PawnsNearSegment(lastTargetPos, caster.Map, 3, false).OfType<Pawn>())
            {
                if ((possibleTarget.Faction == currentTarget.Pawn?.Faction) && possibleTarget.Faction.HostileTo(caster.Faction) && !possibleTarget.Downed && CanHitFromCellIgnoringRange(Caster.Position, possibleTarget, out IntVec3 dest))
                {
                    newTarget = possibleTarget;
                    break;
                }
            }


            if (newTarget != null)
            {
                currentTarget = new LocalTargetInfo(newTarget);
                lastTarget = currentTarget;
                lastTargetPos = currentTarget.Cell;
                shootingAtDowned = false;
                if (caster is Building_TurretGunCE bt)
                {
                    float curRotation = (currentTarget.Cell.ToVector3Shifted() - bt.DrawPos).AngleFlat();
                    bt.top.CurRotation = curRotation;
                }
                return true;
            }
            shootingAtDowned = true;
            return false;
        }
        return false;
    }

    public virtual void RecalculateWarmupTicks()
    {
    }

    public override bool TryStartCastOn(LocalTargetInfo castTarg, LocalTargetInfo destTarg, bool surpriseAttack = false, bool canHitNonTargetPawns = true, bool preventFriendlyFire = false, bool nonInterruptingSelfCast = false)
    {
        if (IsStoppedBurstTarget(castTarg))
        {
            CancelSubsequentShotWarmup();
            return false;
        }
        bool startedCasting = base.TryStartCastOn(castTarg, destTarg, surpriseAttack, canHitNonTargetPawns, preventFriendlyFire, nonInterruptingSelfCast);
        if (startedCasting)
        {
            if (this.repeating && this.WarmupTime > 0f) // now warming up
            {
                this.RecalculateWarmupTicks();
            }
        }
        else
        {
            CancelSubsequentShotWarmup();
        }
        return startedCasting;
    }

    protected virtual bool KeepBurstOnNoShootLine(bool suppressing, out ShootLine shootLine)
    {
        // Tracking no longer locks a valid solution, but losing sight must retain the
        // original interruption/last-position/suppression policy.
        bool locked = UsesBurstTracking ? !didRetarget && MidBurst : LockRotationAndAngle;
        var action = BurstTrackingState.LostSight(lastShootLine.HasValue, locked,
            VerbPropsCE.interruptibleBurst, suppressing, currentTarget.IsValid && !currentTarget.ThingDestroyed);
        if (action == BurstSightAction.Stop)
        {
            shootLine = default;
            return false;
        }
        shootLine = lastShootLine.Value;
        if (action == BurstSightAction.HoldLastPosition)
        {
            heldBurstLine = true;
            currentTarget = new LocalTargetInfo(lastTargetPos);
            lastExactPos = lastTargetPos.ToVector3Shifted();
        }
        else
        {
            lastShootLine = shootLine = new ShootLine(caster.Position, currentTarget.Cell);
            lastExactPos = currentTarget.Cell.ToVector3Shifted();
        }
        return true;
    }
    /// <summary>
    /// Fires a projectile using the new aiming system
    /// </summary>
    /// <returns>True for successful shot, false otherwise</returns>
    public override bool TryCastShot()
    {
        didRetarget = adaptiveRoundPrepared ? adaptiveRoundRetargeted : Retarget();
        doRetarget = true;
        var props = VerbPropsCE;
        var midBurst = numShotsFired > 0;
        var suppressing = CompFireModes?.CurrentAimMode == AimMode.SuppressFire;
        heldBurstLine = false;
        LocalTargetInfo fireTarget = currentTarget;
        if (holdAdaptiveSolution)
        {
            fireTarget = new LocalTargetInfo(new Vector3((float)burstControl.LastPosition.X, 0, (float)burstControl.LastPosition.Z).ToIntVec3());
            heldBurstLine = true;
            lastShotRotation = (float)burstControl.Rotation;
            lastShotAngle = (float)burstControl.Elevation * Mathf.Deg2Rad;
        }

        // Cases
        // 1: Can hit target, set our previous shoot line
        //    Cannot hit target
        //      Target exists
        //        Mid burst
        // 2: Check if we should continue shooting
        if (TryFindCEShootLineFromTo(caster.Position, fireTarget, out var shootLine, out var targetLoc)) // Case 1
        {
            if (holdAdaptiveSolution)
                targetLoc = new Vector3((float)burstControl.LastPosition.X, 0, (float)burstControl.LastPosition.Z);
            lastShootLine = shootLine;
            lastExactPos = targetLoc;
        }
        else if (holdAdaptiveSolution || !KeepBurstOnNoShootLine(suppressing, out shootLine))// Case 2. We cannot hit the current target, check if we should continue shooting
        {
            CancelSubsequentShotWarmup();
            return false;
        }
        if (projectilePropsCE.pelletCount < 1)
        {
            Log.Error(EquipmentSource.LabelCap + " tried firing with pelletCount less than 1.");
            CancelSubsequentShotWarmup();
            return false;
        }
        bool instant = false;

        float spreadDegrees = 0;
        float aperatureSize = 0;
        int ticksToTruePosition = VerbPropsCE.ticksToTruePosition;

        if (Projectile.projectile is ProjectilePropertiesCE pprop)
        {
            instant = pprop.isInstant;
            spreadDegrees = (EquipmentSource?.GetStatValue(CE_StatDefOf.ShotSpread) ?? 0) * pprop.spreadMult;
            aperatureSize = 0.03f;
        }

        ShiftVecReport report = ShiftVecReportFor(fireTarget, targetLoc.ToIntVec3());
        if (holdAdaptiveSolution) report.shotDist = (targetLoc - caster.TrueCenter()).MagnitudeHorizontal();
        bool pelletMechanicsOnly = false;
        for (int i = 0; i < projectilePropsCE.pelletCount; i++)
        {

            ProjectileCE projectile = SpawnProjectile();
            GenSpawn.Spawn(projectile, shootLine.Source, caster.Map);
            ShiftTarget(report, targetLoc, out projectile.intendedTargetHeight, pelletMechanicsOnly, instant);

            //New aiming algorithm
            projectile.canTargetSelf = false;

            var targetDistance = (sourceLoc - fireTarget.Cell.ToIntVec2.ToVector2Shifted()).magnitude;

            projectile.minCollisionDistance = GetMinCollisionDistance(targetDistance);
            projectile.intendedTarget = fireTarget;
            projectile.mount = caster.Position.GetThingList(caster.Map).FirstOrDefault(t => t is Pawn && t != caster);
            projectile.AccuracyFactor = report.accuracyFactor * report.swayDegrees * ((numShotsFired + 1) * 0.75f);

            if (EquipmentSource?.TryGetComp(out CompUniqueWeapon comp) ?? false)
            {
                foreach (WeaponTraitDef trait in comp.TraitsListForReading)
                {
                    if (trait.damageDefOverride != null)
                    {
                        projectile.damageDefOverride = trait.damageDefOverride;
                    }
                    if (!trait.extraDamages.NullOrEmpty())
                    {
                        projectile.extraDamages.AddRange(trait.extraDamages);
                    }
                    if (trait is CustomWeaponTraitDef { explosionOverride: { radius: > 0f } } customTrait)
                    {
                        projectile.traitExplosion = customTrait.explosionOverride;
                    }
                    if (trait is CustomWeaponTraitDef { homingAcceleration: > 0f } homingTrait)
                    {
                        projectile.homingAcceleration = homingTrait.homingAcceleration;
                        projectile.forcedTrajectoryWorker = HomingBulletTrajectoryWorker.Instance;
                    }
                }
            }

            if (instant)
            {
                var shotHeight = ShotHeight;
                float tsa = holdAdaptiveSolution ? 0 : AdjustShotHeight(caster, fireTarget, ref shotHeight);
                projectile.RayCast(
                    Shooter,
                    verbProps,
                    sourceLoc,
                    shotAngle + tsa,
                    shotRotation,
                    shotHeight,
                    ShotSpeed,
                    spreadDegrees,
                    aperatureSize,
                    EquipmentSource,
                    effectiveRange: EffectiveRange);
            }
            else
            {
                projectile.Launch(
                    Shooter,    //Shooter instead of caster to give turret operators' records the damage/kills obtained
                    sourceLoc,
                    shotAngle,
                    shotRotation,
                    ShotHeight,
                    ShotSpeed,
                    EquipmentSource,
                    distance);
            }
            NotifySubsequentShotFired(!pelletMechanicsOnly);
            pelletMechanicsOnly = true;
        }

        /*
         * Notify the lighting tracker that shots fired with muzzle flash value of VerbPropsCE.muzzleFlashScale
         */
        LightingTracker.Notify_ShotsFiredAt(caster.Position, intensity: Mathf.Max(0, VerbPropsCE.muzzleFlashScale * projectilePropsCE.muzzleFlashMultiplier + projectilePropsCE.muzzleFlashOffset));
        pelletMechanicsOnly = false;
        numShotsFired++;
        if (ShooterPawn != null)
        {
            if (CompReloadable != null)
            {
                CompReloadable.UsedOnce();
            }
        }
        lastShotTick = Find.TickManager.TicksGame;

        if (EquipmentSource != null && projectilePropsCE != null && Rand.Chance(projectilePropsCE.weaponDeteriorationChance))
        {
            return TryDamageWeapon(projectilePropsCE, targetLoc);
        }

        return true;
    }

    // Shared with compatibility verbs that implement their own projectile loop.
    protected void CancelSubsequentShotWarmup()
    {
        subsequentShotState.CancelWarmup();
        pendingShotRecoil = 0;
    }

    protected void NotifySubsequentShotFired(bool firstPellet)
    {
        if (firstPellet && adaptiveRoundPrepared) burstControl.RecordEmission();
        if (!subsequentShotState.RecordShot(numShotsFired == 0, pendingShotRecoil,
            Controller.settings.FasterRepeatShots, CompAmmo?.HasMagazine != false, firstPellet))
        {
            return;
        }
        lastRecoilDeg = subsequentShotState.BurstRecoil;
        storedShotReduction = subsequentShotState.HasPreviousShot ? subsequentShotState.PreviousMultiplier : null;
        repeating = true;
    }

    protected virtual ProjectileCE SpawnProjectile()
    {
        return (ProjectileCE)ThingMaker.MakeThing(Projectile, null);
    }

    public override void OrderForceTarget(LocalTargetInfo target)
    {
        if (CasterPawn != null
            && !this.verbProps.IsMeleeAttack
            && CasterPawn.mindState.MeleeThreatStillThreat
            && !this.verbProps.ai_ProjectileLaunchingIgnoresMeleeThreats
            && CasterPawn.mindState.meleeThreat.Position.AdjacentTo8WayOrInside(CasterPawn.Position))
        {
            Messages.Message("MessageCantShootInMelee".Translate(), this.CasterPawn, MessageTypeDefOf.RejectInput,
                false);
            return;
        }

        stoppedBurstTarget = null;
        ResetAdaptiveBurst(false);
        base.OrderForceTarget(target);
    }

    /// <summary>
    /// Highlight the explosion radius for this projectile.
    /// This is mostly a carbon copy of the corresponding vanilla logic.
    /// </summary>
    public override float HighlightFieldRadiusAroundTarget(out bool needLOSToCenter)
    {
        needLOSToCenter = true;
        ThingDef projectile = this.Projectile;
        if (projectile == null)
        {
            return 0f;
        }
        float explosionRadiusForDisplay = projectile.projectile.explosionRadius + projectile.projectile.explosionRadiusDisplayPadding;
        float forcedMissRadius = this.verbProps.ForcedMissRadius;
        if (forcedMissRadius > 0f && this.verbProps.burstShotCount > 1)
        {
            explosionRadiusForDisplay += forcedMissRadius;
        }
        return explosionRadiusForDisplay;
    }

    protected float GetMinCollisionDistance(float targetDistance)
    {
        var shortRangeMinCollisionDistance = 1.5f;
        var longRangeMinCollisionDistMult = 0.2f;
        if (targetDistance <= shortRangeMinCollisionDistance / longRangeMinCollisionDistMult)
        {
            //For targets at close ranges, skip collisions up to 1.5 cells away (avoids shooter embrasure diagonal collisions),
            //or 75% of the way to the target, whichever is closer.
            return Mathf.Min(shortRangeMinCollisionDistance, targetDistance * 0.75f);
        }
        else
        {
            //At longer ranges, skip collisions on a small % of the flight path,
            //so pawns don't blow themselves up or mag-dump into a wall if weapon sway causes the projectiles to glance hit an obstruction close to the LOS line.
            return targetDistance * longRangeMinCollisionDistMult;
        }
    }

    /// <summary>
    /// This is a custom CE ticker. Since the vanilla VerbTick() method is non-virtual we need to detour VerbTracker and make it call this method in addition to the vanilla ticker in order to
    /// add custom ticker functionality.
    /// </summary>
    public virtual void VerbTickCE()
    {
    }
    public int BurstWarmupTicksLeft
    {
        get
        {
            if (caster is Building_TurretGunCE turret)
            {
                return turret.burstWarmupTicksLeft;

            }
            else if (this.WarmupStance != null)
            {
                return this.WarmupStance.ticksLeft;
            }
            Log.Error("Verb caster is not a turret and does not have a WarmupStance");
            return -1;
        }
        set
        {
            if (caster is Building_TurretGunCE turret)
            {
                if (turret.burstWarmupTicksLeft > 0)  //Turrets call beginBurst() when starting to fire a burst, and when starting the final aiming part of an aimed shot.  We only want apply changes to warmup.
                {
                    turret.burstWarmupTicksLeft = value;
                }
            }
            else if (this.WarmupStance != null)
            {
                this.WarmupStance.ticksLeft = value;
            }
            else
            {
                Log.Error("Verb caster is not a turret and does not have a WarmupStance");
            }
        }
    }


    #region Line of Sight Utility

    /* Line of sight calculating methods
     *
     * Copied from vanilla Verse.Verb class, the only change here is usage of our own validator for partial cover checks. Copy-paste should be kept up to date with vanilla
     * and if possible replaced with a cleaner solution.
     *
     * -NIA
     */

    private new List<IntVec3> tempLeanShootSources = new List<IntVec3>();
    public virtual bool TryFindCEShootLineFromTo(IntVec3 root, LocalTargetInfo targ, out ShootLine resultingLine)
    {
        Vector3 _;
        return TryFindCEShootLineFromTo(root, targ, out resultingLine, out _);
    }
    public virtual bool TryFindCEShootLineFromTo(IntVec3 root, LocalTargetInfo targ, out ShootLine resultingLine, out Vector3 targetPos)
    {
        targetPos = targ.Thing is Pawn ? targ.Thing.TrueCenter() : targ.Cell.ToVector3Shifted();
        if (targ.HasThing && targ.Thing.Map != caster.Map)
        {
            resultingLine = default(ShootLine);
            return false;
        }
        if (EffectiveRange <= ShootTuning.MeleeRange) // If this verb has a MAX range up to melee range (NOT a MIN RANGE!)
        {
            resultingLine = new ShootLine(root, targetPos.ToIntVec3());
            return ReachabilityImmediate.CanReachImmediate(root, targ, caster.Map, PathEndMode.Touch, null);
        }
        CellRect cellRect = (!targ.HasThing) ? CellRect.SingleCell(targ.Cell) : targ.Thing.OccupiedRect();
        if (OutOfRange(root, targ, cellRect))
        {
            resultingLine = new ShootLine(root, targetPos.ToIntVec3());
            return false;
        }
        //if (!this.verbProps.NeedsLineOfSight) This method doesn't consider the currently loaded projectile
        if (Projectile.projectile.flyOverhead)
        {
            resultingLine = new ShootLine(root, targetPos.ToIntVec3());
            return true;
        }

        // First check current cell for early opt-out
        IntVec3 dest;
        var shotSource = root.ToVector3Shifted();
        shotSource.y = ShotHeight;

        // Adjust for multi-tile turrets
        if (caster.def.building?.IsTurret ?? false)
        {
            shotSource = ShotSource;
        }

        if (CanHitFromCellIgnoringRange(shotSource, targ, out dest))
        {
            // targetPos stays the pawn's real position; dest is just the cell for the shoot line.
            // (it used to be overwritten with the cell center here. that's the bug I just buried.)
            resultingLine = new ShootLine(root, dest);
            return true;
        }

        // For pawns, calculate possible lean locations
        if (CasterIsPawn)
        {
            ShootLeanUtility.LeanShootingSourcesFromTo(root, cellRect.ClosestCellTo(root), caster.Map, tempLeanShootSources);
            foreach (var leanLoc in tempLeanShootSources.OrderBy(c => c.DistanceTo(targ.Cell)))
            {
                var leanOffset = 0.5f - 0.001f; // -0.001f ensures rounding works as intended regardless of whether leanOffset is positive or negative
                var leanPosOffset = (leanLoc - root).ToVector3() * leanOffset;
                if (CanHitFromCellIgnoringRange(shotSource + leanPosOffset, targ, out dest))
                {
                    resultingLine = new ShootLine(leanLoc, dest);
                    return true;
                }
            }
        }

        resultingLine = new ShootLine(root, targ.Cell);
        return false;
    }

    private bool CanHitFromCellIgnoringRange(Vector3 shotSource, LocalTargetInfo targ, out IntVec3 goodDest)
    {
        if (targ.Thing != null && targ.Thing.Map != caster.Map)
        {
            goodDest = IntVec3.Invalid;
            return false;
        }

        if (CanHitCellFromCellIgnoringRange(shotSource, targ.Cell, targ.Thing))
        {
            goodDest = targ.Cell;
            return true;
        }
        goodDest = IntVec3.Invalid;
        return false;
    }

    // Added targetThing to parameters so we can calculate its height
    protected virtual bool CanHitCellFromCellIgnoringRange(Vector3 shotSource, IntVec3 targetLoc, Thing targetThing = null)
    {
        // Vanilla checks
        if (verbProps.mustCastOnOpenGround && (!targetLoc.Standable(caster.Map) || caster.Map.thingGrid.CellContains(targetLoc, ThingCategory.Pawn)))
        {
            return false;
        }
        if (verbProps.requireLineOfSight)
        {
            // Calculate shot vector
            Vector3 targetPos;
            if (targetThing != null)
            {
                float shotHeight = shotSource.y;
                AdjustShotHeight(caster, targetThing, ref shotHeight);
                shotSource.y = shotHeight;
                Vector3 targDrawPos = targetThing.DrawPos;
                targetPos = new Vector3(targDrawPos.x, new CollisionVertical(targetThing).Max, targDrawPos.z);
                var targPawn = targetThing as Pawn;
                if (targPawn != null)
                {
                    targetPos += targPawn.Drawer.leaner.LeanOffset * 0.6f;
                }
            }
            else
            {
                targetPos = targetLoc.ToVector3Shifted();
            }
            Ray shotLine = new Ray(shotSource, (targetPos - shotSource));

            // Create validator to check for intersection with partial cover
            var aimMode = CompFireModes?.CurrentAimMode;

            Predicate<IntVec3> CanShootThroughCell = (IntVec3 cell) =>
            {
                float ch = LightingTracker.HighestCoverAt(cell);
                if (ch < shotSource.y)
                {
                    return true;
                }
                Thing cover = cell.GetFirstPawn(caster.Map) ?? cell.GetCover(caster.Map);

                if (cover != null && cover != ShooterPawn && cover != caster && cover != targetThing && !cover.IsPlant() && !(cover is Pawn && cover.HostileTo(caster)))
                {
                    //Shooter pawns don't attempt to shoot targets partially obstructed by their own faction members or allies, except when close enough to fire over their shoulder
                    if (cover is Pawn { Downed: false, Faction: not null } cellPawn && ShooterPawn?.Faction != null && (ShooterPawn.Faction == cellPawn.Faction || ShooterPawn.Faction.RelationKindWith(cellPawn.Faction) == FactionRelationKind.Ally) && !cellPawn.AdjacentTo8WayOrInside(caster))
                    {
                        return false;
                    }

                    // Skip this check entirely if we're doing suppressive fire and cell is adjacent to target
                    if ((VerbPropsCE.ignorePartialLoSBlocker || aimMode == AimMode.SuppressFire) && cover.def.Fillage != FillCategory.Full)
                    {
                        return true;
                    }

                    Bounds bounds = CE_Utility.GetBoundsFor(cover);

                    // Simplified calculations for adjacent cover for gameplay purposes
                    if (cover.def.Fillage != FillCategory.Full && cover.AdjacentTo8WayOrInside(caster))
                    {
                        // Sanity check to prevent stuff behind us blocking LoS
                        var cellTargDist = cell.DistanceTo(targetLoc);
                        var shotTargDist = shotSource.ToIntVec3().DistanceTo(targetLoc);

                        if (shotTargDist > cellTargDist)
                        {
                            return cover is Pawn || bounds.size.y < shotSource.y;
                        }
                    }

                    // Check for intersect
                    if (bounds.IntersectRay(shotLine))
                    {
                        if (Controller.settings.DebugDrawPartialLoSChecks)
                        {
                            caster.Map.debugDrawer.FlashCell(cell, 0, bounds.extents.y.ToString());
                        }
                        return false;
                    }

                    if (Controller.settings.DebugDrawPartialLoSChecks)
                    {
                        caster.Map.debugDrawer.FlashCell(cell, 0.7f, bounds.extents.y.ToString());
                    }
                }

                return true;
            };

            // Add validator to parameters
            foreach (IntVec3 curCell in GenSightCE.PointsOnLineOfSight(shotSource, targetLoc.ToVector3Shifted()))
            {
                if (Controller.settings.DebugDrawPartialLoSChecks)
                {
                    caster.Map.debugDrawer.FlashCell(curCell, 0.4f);
                }
                if (curCell != shotSource.ToIntVec3() && curCell != targetLoc && !CanShootThroughCell(curCell))
                {
                    return false;
                }
            }
        }
        return true;
    }

    private bool TryDamageWeapon(ProjectilePropertiesCE pprop, Vector3 targetLoc, bool canDestroy = true)
    {
        float damageToWeapon = pprop.weaponDeteriorationHP.RandomInRange;
        //cache weapon position and map before caster is destroyed
        Vector3? weaponPosition = EquipmentSource.DrawPosHeld;
        ThingWithComps damageTaker = EquipmentSource;

        if (caster is Building_TurretGunCE turret)
        {
            damageTaker = turret;
            weaponPosition = turret.DrawPos;
        }

        if (!canDestroy && damageTaker.HitPoints < Mathf.Ceil(damageToWeapon))
        {
            return true;
        }

        Map casterMap = Caster.Map;

        //decimal damage is applied here because there is no way to tell if it was triggered otherwise
        float decimalPart = damageToWeapon % 1;
        float integerPart = Mathf.Floor(damageToWeapon);
        DamageInfo dInfo = new DamageInfo(DamageDefOf.Bullet, integerPart);

        bool tookDamage = false;

        if (integerPart > 0)
        {
            damageTaker?.TakeDamage(dInfo);
            tookDamage = true;
        }

        //apply decimal part via chance, as item hp is integer
        if (Rand.Chance(decimalPart))
        {
            dInfo.amountInt = 1;
            damageTaker?.TakeDamage(dInfo);
            tookDamage = true;
        }

        if (tookDamage)
        {
            if (weaponPosition != null)
            {
                //simplified gun position calculation, because the exact spot doesn't matter here
                Vector3 gunPosition = (Vector3)weaponPosition +
                                      (((Vector3)(targetLoc - weaponPosition)).normalized * 0.75f);
                FleckCreationData dataStatic =
                    FleckMaker.GetDataStatic(gunPosition, casterMap, CE_FleckDefOf.Fleck_HeatGlow_API);
                casterMap.flecks.CreateFleck(dataStatic);
            }

            if (damageTaker?.HitPoints <= 0)
            {
                burstShotsLeft = 0;

                //Cancel shooter's job when destroying weapon
                if (caster is Pawn casterPawn && casterPawn.Spawned)
                {
                    if (casterPawn.stances.curStance is Stance_Warmup)
                    {
                        casterPawn.stances.CancelBusyStanceSoft();
                    }

                    if (casterPawn.CurJob != null)
                    {
                        casterPawn.jobs.EndCurrentJob(JobCondition.Incompletable);
                    }
                }

                return false;
            }
        }
        return true;
    }

    #endregion

    #endregion
}
