using CombatExtended.Utilities;
using Xunit;

namespace Tests;

public class ArmorDeflectionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BeamRepeaterWithoutPenetrationProducesNoBluntPenetration(bool partialPen)
    {
        Assert.Equal(0f, ArmorDeflection.PenetrationMultiplier(0f, 12f, 0f, 12f, partialPen));
        Assert.Equal(0f, ArmorDeflection.PenetrationMultiplier(0f, 8f, 0f, 8f, partialPen));
    }

    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(10f, 0f)]
    [InlineData(-1f, 12f)]
    [InlineData(float.NaN, 12f)]
    [InlineData(float.PositiveInfinity, 12f)]
    [InlineData(10f, float.NaN)]
    [InlineData(10f, float.PositiveInfinity)]
    public void InvalidAttackValuesCannotProduceANonfiniteMultiplier(float penetration, float damage)
    {
        Assert.Equal(0f, ArmorDeflection.PenetrationMultiplier(penetration, damage, 0f, 0f, true));
        Assert.Equal(0f, ArmorDeflection.PenetrationMultiplier(penetration, damage, 0f, 0f, false));
    }

    [Theory]
    [InlineData(10f, 12f, 10f, 12f, false, 1f)]
    [InlineData(10f, 12f, 5f, 6f, false, 0.5f)]
    [InlineData(10f, 12f, 5f, 6f, true, 0.25f)]
    [InlineData(10f, 12f, 0f, 0f, true, 1f)]
    [InlineData(10f, 12f, 10f, 12f, true, 0f)]
    public void OrdinaryDeflectionsAndPartialPenetrationsKeepTheirExistingMultiplier(
        float penetration, float damage, float remainingPenetration, float remainingDamage, bool partialPen, float expected)
    {
        Assert.Equal(expected, ArmorDeflection.PenetrationMultiplier(
            penetration, damage, remainingPenetration, remainingDamage, partialPen));
    }
}
