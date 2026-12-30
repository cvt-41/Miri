using Miri.Core;
using Miri.Pet;

namespace Miri.Tests;

public class SmokeTests
{
    [Fact]
    public void NewKittenStartsIdleAndFalling()
    {
        var b = new PetBehaviour();
        Assert.Equal(PetMood.Idle, b.Mood);
        Assert.Equal(PetState.Falling, b.State);
    }
}
