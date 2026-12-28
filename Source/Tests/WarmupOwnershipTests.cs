using CombatExtended;
using Verse;
using Xunit;

namespace Tests;

public class WarmupOwnershipTests
{
    [Fact]
    public void IndependentCastNeedsNoPawnStanceAndNeverReadsDiagnosticGetter()
    {
        var pawn = new Pawn();
        var verb = new Verb_LaunchProjectileCE { caster = pawn };
        for (int i = 0; i < 100; i++) Assert.False(verb.TryCaptureOwnedWarmup(out _));
        Assert.Equal(0, verb.DiagnosticReads);
        Assert.Null(pawn.stances.curStance);
    }

    [Fact]
    public void AnotherWeaponsWarmupIsNeverBorrowed()
    {
        var pawn = new Pawn();
        var primary = new Verb_LaunchProjectileCE { caster = pawn };
        var secondary = new Verb_LaunchProjectileCE { caster = pawn };
        var stance = new Stance_Warmup { verb = primary, ticksLeft = 120 };
        pawn.stances.curStance = stance;
        Assert.False(secondary.TryCaptureOwnedWarmup(out _));
        Assert.Equal(120, stance.ticksLeft);
        Assert.Same(stance, pawn.stances.curStance);
        Assert.Equal(0, secondary.DiagnosticReads);
    }

    [Theory]
    [InlineData(120, 0.25f, 30)]
    [InlineData(60, 0.5f, 30)]
    [InlineData(100, 0.1f, 10)]
    [InlineData(80, 1f, 80)]
    public void OwnedNativeWarmupRetainsExistingMultiplication(int ticks, float multiplier, int expected)
    {
        var pawn = new Pawn();
        var verb = new Verb_LaunchProjectileCE { caster = pawn };
        var stance = new Stance_Warmup { verb = verb, ticksLeft = ticks };
        pawn.stances.curStance = stance;
        Assert.True(verb.TryCaptureOwnedWarmup(out var owner));
        Assert.True(owner.TryApply(multiplier));
        Assert.Equal(expected, stance.ticksLeft);
    }

    [Fact]
    public void NativeTurretReductionRequiresTheSameLiveCountdown()
    {
        var turret = new Building_TurretGunCE { burstWarmupTicksLeft = 100 };
        var verb = new Verb_LaunchProjectileCE { caster = turret };
        Assert.True(verb.TryCaptureOwnedWarmup(out var owner));
        Assert.True(owner.TryApply(0.5f));
        Assert.Equal(50, turret.burstWarmupTicksLeft);
        Assert.False(owner.TryApply(0.25f));
        Assert.Equal(50, turret.burstWarmupTicksLeft);
    }

    [Fact]
    public void DetachedOrChangedOwnerCannotReceiveAReduction()
    {
        var pawn = new Pawn();
        var verb = new Verb_LaunchProjectileCE { caster = pawn };
        var stance = new Stance_Warmup { verb = verb, ticksLeft = 100 };
        pawn.stances.curStance = stance;
        Assert.True(verb.TryCaptureOwnedWarmup(out var owner));
        pawn.stances.curStance = new Stance_Warmup { verb = verb, ticksLeft = 100 };
        Assert.False(owner.TryApply(0.5f));
        Assert.Equal(100, stance.ticksLeft);
        pawn.stances.curStance = stance;
        stance.verb = new Verb_LaunchProjectileCE();
        Assert.False(owner.IsCurrent);
        stance.verb = verb;
        stance.ticksLeft--;
        Assert.False(owner.IsCurrent);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void NonpositiveCountdownsHaveNoReductionOwner(int ticks)
    {
        var pawn = new Pawn();
        var verb = new Verb_LaunchProjectileCE { caster = pawn };
        pawn.stances.curStance = new Stance_Warmup { verb = verb, ticksLeft = ticks };
        Assert.False(verb.TryCaptureOwnedWarmup(out _));
        verb.caster = new Building_TurretGunCE { burstWarmupTicksLeft = ticks };
        Assert.False(verb.TryCaptureOwnedWarmup(out _));
    }

    [Fact]
    public void WarmedOwnershipChecksAllocateNothing()
    {
        var pawn = new Pawn();
        var verb = new Verb_LaunchProjectileCE { caster = pawn };
        pawn.stances.curStance = new Stance_Warmup { verb = verb, ticksLeft = 100 };
        for (int i = 0; i < 100; i++) verb.TryCaptureOwnedWarmup(out _);
        long before = System.GC.GetAllocatedBytesForCurrentThread();
        bool valid = true;
        for (int i = 0; i < 10000; i++) valid &= verb.TryCaptureOwnedWarmup(out var owner) && owner.IsCurrent;
        long bytes = System.GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(valid);
        Assert.Equal(0, bytes);
    }
}
