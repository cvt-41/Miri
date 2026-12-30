using Miri.App;
using Miri.Pet;

namespace Miri.Tests;

public sealed class WardrobeTests
{
    [Theory]
    [InlineData("auto", false, "mai", Outfit.None)]
    [InlineData("auto", true, "mai", Outfit.TetMai)]
    [InlineData("auto", true, "DAO", Outfit.TetDao)]
    [InlineData("none", true, "mai", Outfit.None)]
    [InlineData("mai", false, "dao", Outfit.TetMai)]
    [InlineData("dao", false, "mai", Outfit.TetDao)]
    [InlineData(null, true, null, Outfit.TetMai)]
    [InlineData("typo", false, "mai", Outfit.None)]
    public void Hers(string? choice, bool inSeason, string? flower, Outfit want) => Assert.Equal(want, Wardrobe.Hers(choice, inSeason, flower));

    [Theory]
    [InlineData("auto", false, "normal")]
    [InlineData("auto", true, "tet")]
    [InlineData("everyday", true, "normal")]
    [InlineData("tet", false, "tet")]
    [InlineData(null, true, "tet")]
    public void Other(string? choice, bool inSeason, string want) => Assert.Equal(want, Wardrobe.Other(choice, inSeason));
}
