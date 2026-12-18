using WealthPortal.Application.Assistant;

namespace WealthPortal.UnitTests.Assistant;

public class PiiRedactorTests
{
    [Theory]
    [InlineData("My PAN is ABCDE1234F.", "My PAN is [PAN].")]
    [InlineData("pan abcde1234f", "pan [PAN]")]
    [InlineData("Aadhaar 2345 6789 0123 here", "Aadhaar [AADHAAR] here")]
    [InlineData("Aadhaar 234567890123", "Aadhaar [AADHAAR]")]
    [InlineData("card 4111 1111 1111 1111", "card [CARD]")]
    [InlineData("card 4111-1111-1111-1111!", "card [CARD]!")]
    [InlineData("call +91 98765 43210 now", "call [PHONE] now")]
    [InlineData("call 9876543210", "call [PHONE]")]
    [InlineData("mail ira.sharma+x@mail.example.co.in please", "mail [EMAIL] please")]
    [InlineData("account 123456789", "account [ACCOUNT]")]
    [InlineData("IFSC HDFC0001234", "IFSC [IFSC]")]
    [InlineData("call 987-654-3210", "call [PHONE]")]
    [InlineData("PAN ABCDE 1234 F ok", "PAN [PAN] ok")]
    [InlineData("account 1234 5678 901", "account [ACCOUNT]")]
    public void Identifiers_are_replaced(string input, string expected) =>
        Assert.Equal(expected, PiiRedactor.Redact(input));

    [Theory]
    [InlineData("I paid Rs 50,000 on 12 November 2026")]
    [InlineData("Application AV-2026-000042 is pending")]
    [InlineData("Waiting 15 days, PIN code 500081")]
    [InlineData("It was about 2026 a while ago")]
    [InlineData("Tickets TK-2026-000007 and AV-2026-123456")]
    public void Ordinary_numbers_survive(string input) => Assert.Equal(input, PiiRedactor.Redact(input));

    [Fact]
    public void Known_names_are_replaced_as_whole_words() =>
        Assert.Equal("Dear [NAME], the [NAME] family and Iraq", PiiRedactor.Redact("Dear Ira, the SHARMA family and Iraq", "Ira", "Sharma"));

    [Fact]
    public void Large_hostile_input_finishes_quickly()
    {
        var text = new string('a', 4000) + "@" + new string('1', 4000);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        PiiRedactor.Redact(text);
        Assert.True(watch.ElapsedMilliseconds < 2000, $"took {watch.ElapsedMilliseconds} ms");
    }
}
