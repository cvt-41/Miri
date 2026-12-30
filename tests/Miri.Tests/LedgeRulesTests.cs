using Miri.Pet;

namespace Miri.Tests;

// Contract (Design.md, Cycle 2 task 3):
//   public static class LedgeRules {
//     bool ShouldRelease(bool hasLedge, PetState state, long floorKey, long ledgeKey,
//                        double secondsSinceSet, double secondsOffLedge);
//   }
//   true only when: hasLedge, secondsSinceSet >= 2, state is grounded (Sitting/Walking/WalkingTo/Sleeping),
//   floorKey != ledgeKey and secondsOffLedge >= 1.5. Jumping/Falling/Pointing/Dragged never release.
public class LedgeRulesTests
{
    private const long Ledge = 42, Other = 7;

    [Fact] public void NoLedgeNothingToRelease() => Assert.False(LedgeRules.ShouldRelease(false, PetState.Sitting, Other, Ledge, 10, 10));
    [Fact] public void ReleasedWhenGroundedElsewhereLongEnough() => Assert.True(LedgeRules.ShouldRelease(true, PetState.Sitting, Other, Ledge, 10, 1.6));
    [Fact] public void NotYetAfter1_4s() => Assert.False(LedgeRules.ShouldRelease(true, PetState.Sitting, Other, Ledge, 10, 1.4));
    [Fact] public void GraceAfterSet() => Assert.False(LedgeRules.ShouldRelease(true, PetState.Sitting, Other, Ledge, 1.9, 1.9));
    [Fact] public void StillOnTheLedge() => Assert.False(LedgeRules.ShouldRelease(true, PetState.Walking, Ledge, Ledge, 60, 60));

    [Theory]
    [InlineData(PetState.Sitting)]
    [InlineData(PetState.Walking)]
    [InlineData(PetState.WalkingTo)]
    [InlineData(PetState.Sleeping)]
    public void GroundedStatesRelease(PetState s) => Assert.True(LedgeRules.ShouldRelease(true, s, Other, Ledge, 10, 5));

    [Theory]
    [InlineData(PetState.Falling)]
    [InlineData(PetState.Jumping)]
    [InlineData(PetState.Pointing)]   // play pounce perches up to 6 s
    [InlineData(PetState.Dragged)]
    public void AirborneOrPerchedNeverRelease(PetState s) => Assert.False(LedgeRules.ShouldRelease(true, s, Other, Ledge, 10, 5));
}
