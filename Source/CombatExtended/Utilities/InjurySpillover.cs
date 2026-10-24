using System;

namespace CombatExtended.Utilities;

internal static class InjurySpillover
{
    internal static bool TryGetSeverity(float totalDamage, float partHealth, out float severity)
    {
        severity = 0f;
        // A blocked hit on an already destroyed outer part must not create a 0/0 injury on its parent.
        if (totalDamage <= 0f || float.IsNaN(totalDamage) || float.IsInfinity(totalDamage)
                || partHealth < 0f || float.IsNaN(partHealth) || float.IsInfinity(partHealth)
                || partHealth > totalDamage)
        {
            return false;
        }

        float spillover = totalDamage - (partHealth * partHealth / totalDamage);
        if (float.IsNaN(spillover) || float.IsInfinity(spillover))
        {
            return false;
        }
        severity = spillover <= 0f ? 1f : spillover;
        return true;
    }
}
