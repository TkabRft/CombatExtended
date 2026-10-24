using System;

namespace CombatExtended.Utilities;

internal static class ArmorDeflection
{
    internal static float PenetrationMultiplier(float originalPenetration, float originalDamage,
        float remainingPenetration, float remainingDamage, bool partialPen)
    {
        // Zero-penetration projectiles have no penetration to convert into blunt trauma.
        if (originalPenetration <= 0f || float.IsNaN(originalPenetration) || float.IsInfinity(originalPenetration)
                || originalDamage <= 0f || float.IsNaN(originalDamage) || float.IsInfinity(originalDamage))
        {
            return 0f;
        }

        float multiplier = (partialPen
            ? ((originalPenetration - remainingPenetration) * (originalDamage - remainingDamage) / originalDamage)
            : remainingPenetration) / originalPenetration;
        return multiplier < 0f || float.IsNaN(multiplier) || float.IsInfinity(multiplier) ? 0f : multiplier;
    }
}
