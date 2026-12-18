using WealthPortal.Domain.Customers;
using static WealthPortal.UnitTests.Domain.ProductApplicationTests;
using static WealthPortal.UnitTests.Domain.TestData;

namespace WealthPortal.UnitTests.Domain;

public class CustomerProfileTests
{
    [Fact]
    public void Pan_is_normalised_hashed_and_masked()
    {
        var p = Profile();
        Assert.Equal("ABCDE1234F", p.TaxId);
        Assert.Equal("hash:ABCDE1234F", p.TaxIdHash);
        Assert.Equal("AB******4F", p.MaskedTaxId);
    }

    [Theory]
    [InlineData(2026, 11, 24, 30)] // day before the 31st birthday
    [InlineData(2026, 11, 26, 31)] // birthday
    public void Age_counts_the_birthday_itself(int y, int m, int d, int expected) =>
        Assert.Equal(expected, Profile(birthYear: 1995).AgeOn(new DateOnly(y, m, d)));

    [Fact]
    public void Leap_day_birthday_does_not_throw()
    {
        var p = CustomerProfile.Create(CustomerId, Details() with { DateOfBirth = new DateOnly(2000, 2, 29) }, "ABCDE1234F", v => v, Now);
        Assert.Equal(26, p.AgeOn(new DateOnly(2026, 3, 1)));
    }

    [Fact]
    public void Minor_is_refused() =>
        AssertCode("age_invalid", () => CustomerProfile.Create(CustomerId, Details() with { DateOfBirth = new DateOnly(2008, 11, 26) }, "ABCDE1234F", v => v, Now));

    [Theory]
    [InlineData("ABCDE12345")]
    [InlineData("ABCD1234F")]
    [InlineData("1BCDE1234F")]
    public void Bad_pan_is_refused(string pan) =>
        AssertCode("tax_id_invalid", () => CustomerProfile.Create(CustomerId, Details(), pan, v => v, Now));

    [Theory]
    [InlineData("1234567890")]
    [InlineData("98765")]
    [InlineData("98765abcde")]
    public void Bad_phone_is_refused(string phone) =>
        AssertCode("phone_invalid", () => CustomerProfile.Create(CustomerId, Details() with { PhoneNumber = phone }, "ABCDE1234F", v => v, Now));

    private static ProfileDetails Details() => new(
        "Ira Sharma", new DateOnly(1995, 1, 1), "9876543210", "1 Road", "Pune", "Maharashtra", "411001",
        EmploymentType.Salaried, 900_000m, RiskAppetite.Moderate);
}
