using Verse;

namespace CombatExtended;

public partial class Verb_LaunchProjectileCE
{
    // Optional repeat-shot reduction only owns a native countdown for this verb.
    // Independently scheduled verbs may deliberately have no pawn stance.
    internal bool TryCaptureOwnedWarmup(out OwnedWarmup warmup)
    {
        if (caster is Building_TurretGunCE turret && turret.burstWarmupTicksLeft > 0)
        {
            warmup = new OwnedWarmup(this, turret, null, turret.burstWarmupTicksLeft);
            return true;
        }
        if (caster is Pawn pawn && pawn.stances?.curStance is Stance_Warmup stance
            && stance.verb == this && stance.ticksLeft > 0)
        {
            warmup = new OwnedWarmup(this, null, stance, stance.ticksLeft);
            return true;
        }
        warmup = default;
        return false;
    }

    internal readonly struct OwnedWarmup
    {
        private readonly Verb_LaunchProjectileCE verb;
        private readonly Building_TurretGunCE turret;
        private readonly Stance_Warmup stance;
        private readonly int ticks;

        internal OwnedWarmup(Verb_LaunchProjectileCE verb, Building_TurretGunCE turret, Stance_Warmup stance, int ticks)
        {
            this.verb = verb;
            this.turret = turret;
            this.stance = stance;
            this.ticks = ticks;
        }

        internal bool IsCurrent => verb != null && (turret != null
            ? verb.caster == turret && turret.burstWarmupTicksLeft == ticks
            : verb.caster is Pawn pawn && pawn.stances?.curStance == stance
                && stance != null && stance.verb == verb && stance.ticksLeft == ticks);

        internal bool TryApply(float multiplier)
        {
            if (!IsCurrent) return false;
            if (multiplier < 1f)
            {
                int reduced = (int)(ticks * multiplier);
                if (turret != null) turret.burstWarmupTicksLeft = reduced;
                else stance.ticksLeft = reduced;
            }
            return true;
        }
    }
}
