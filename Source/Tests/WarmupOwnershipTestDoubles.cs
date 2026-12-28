// Only the native ownership boundary; the countdown guard itself is production.
namespace Verse
{
    internal sealed partial class Pawn
    {
        internal WarmupStances stances = new();
    }
    internal sealed class WarmupStances { internal object curStance; }
    internal sealed class Stance_Warmup { internal object verb; internal int ticksLeft; }
}
namespace CombatExtended
{
    internal sealed class Building_TurretGunCE : Verse.Thing { internal int burstWarmupTicksLeft; }
    public partial class Verb_LaunchProjectileCE
    {
        internal int DiagnosticReads;
        internal int BurstWarmupTicksLeft
        {
            get { DiagnosticReads++; throw new System.InvalidOperationException("Diagnostic getter must not be used by the optional guard"); }
        }
    }
}
