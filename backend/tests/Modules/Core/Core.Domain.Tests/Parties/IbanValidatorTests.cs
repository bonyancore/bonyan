using Construction.Core.Core.Domain.Parties;
using Xunit;

namespace Construction.Core.Domain.Tests.Parties;

/// <summary>
/// Exercises the real ISO 13616 mod-97 check. The valid IBANs below are published examples,
/// not invented values: a wrong check digit pair must be rejected.
/// </summary>
public sealed class IbanValidatorTests
{
    [Theory]
    [InlineData("GB82WEST12345698765432")]
    [InlineData("DE89370400440532013000")]
    [InlineData("FR1420041010050500013M02606")]
    [InlineData("SA0380000000608010167519")]
    public void Valid_Iban_Passes_Mod97(string iban)
    {
        Assert.True(IbanValidator.TryNormalize(iban, out var normalized));
        Assert.Equal(iban, normalized);
    }

    [Theory]
    [InlineData("GB82WEST12345698765433")] // last digit changed: checksum must fail
    [InlineData("DE89370400440532013001")]
    [InlineData("SA0380000000608010167510")]
    public void Iban_With_Wrong_Check_Digits_Is_Rejected(string iban)
    {
        Assert.False(IbanValidator.TryNormalize(iban, out _));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("NOTANIBAN")]
    [InlineData("GB82")]
    [InlineData("1234567890")]
    public void Malformed_Iban_Is_Rejected(string iban)
    {
        Assert.False(IbanValidator.TryNormalize(iban, out _));
    }

    [Fact]
    public void Spaces_Are_Ignored_When_Normalizing()
    {
        Assert.True(IbanValidator.TryNormalize("GB82 WEST 1234 5698 7654 32", out var normalized));
        Assert.Equal("GB82WEST12345698765432", normalized);
    }

    [Fact]
    public void Mask_Reveals_Only_Last_Four_Characters()
    {
        var masked = IbanValidator.Mask("GB82WEST12345698765432");
        Assert.EndsWith("5432", masked);
        Assert.Equal("GB82WEST12345698765432".Length, masked.Length);
        Assert.DoesNotContain("GB82", masked);
        Assert.Equal(new string('*', masked.Length - 4), masked[..^4]);
    }

    [Fact]
    public void Mask_Never_Returns_The_Full_Value()
    {
        var masked = IbanValidator.Mask("GB82WEST12345698765432");
        Assert.NotEqual("GB82WEST12345698765432", masked);
    }
}
