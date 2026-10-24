using CombatExtended.Utilities;
using Xunit;

namespace Tests;

public class InjurySpilloverTests
{
    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(0f, 10f)]
    [InlineData(-1f, 0f)]
    [InlineData(float.NaN, 0f)]
    [InlineData(float.PositiveInfinity, 0f)]
    [InlineData(float.NegativeInfinity, 0f)]
    [InlineData(10f, float.NaN)]
    [InlineData(10f, float.PositiveInfinity)]
    [InlineData(10f, float.NegativeInfinity)]
    [InlineData(10f, -1f)]
    [InlineData(float.MaxValue, float.MaxValue)]
    public void InvalidOrZeroDamageCannotCreateAParentInjury(float damage, float health)
    {
        Assert.False(InjurySpillover.TryGetSeverity(damage, health, out float severity));
        Assert.Equal(0f, severity);
    }

    [Fact]
    public void AHitThatDoesNotDestroyTheOuterPartDoesNotSpillOver()
    {
        Assert.False(InjurySpillover.TryGetSeverity(9f, 10f, out float severity));
        Assert.Equal(0f, severity);
    }

    [Theory]
    [InlineData(10f, 10f, 1f)]
    [InlineData(20f, 10f, 15f)]
    [InlineData(12f, 8f, 6.6666665f)]
    [InlineData(8f, 0f, 8f)]
    public void ValidHitsKeepTheExistingSpilloverAndMinimumDamage(float damage, float health, float expected)
    {
        Assert.True(InjurySpillover.TryGetSeverity(damage, health, out float severity));
        Assert.Equal(expected, severity);
    }

    [Fact]
    public void BlockedHitBetweenDamagingHitsDoesNotAffectLaterSpillover()
    {
        Assert.True(InjurySpillover.TryGetSeverity(12f, 8f, out float before));
        Assert.False(InjurySpillover.TryGetSeverity(0f, 0f, out _));
        Assert.True(InjurySpillover.TryGetSeverity(12f, 8f, out float after));
        Assert.Equal(before, after);
    }
}
