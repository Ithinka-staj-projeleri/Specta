using Isdlc.Application.Identity;

namespace Isdlc.Application.Tests.Identity;

public class PasswordLinkRulesTests
{
    [Theory]
    [InlineData("elif.yilmaz@isdlc.local", false)]
    [InlineData("biri@ornek.TEST ", false)]
    [InlineData("biri@ornek.example", false)]
    [InlineData("biri@gmail.com", true)]
    [InlineData("biri@local.com.tr", true)]
    public void CanReceiveMail_AddressesKeptForTests_AreRefused(string email, bool expected) =>
        Assert.Equal(expected, PasswordLinkRules.CanReceiveMail(email));

    [Fact]
    public void NewToken_IsLongDifferentAndSafeInAnAddress()
    {
        var tokens = Enumerable.Range(0, 50).Select(_ => PasswordLinkRules.NewToken()).ToList();

        Assert.Equal(50, tokens.Distinct().Count());
        Assert.All(tokens, t => Assert.Matches("^[A-Za-z0-9_-]{43}$", t));
        Assert.All(tokens, t => Assert.Equal(64, PasswordLinkRules.Hash(t).Length));
    }
}
