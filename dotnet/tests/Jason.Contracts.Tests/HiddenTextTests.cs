namespace Jason.Contracts.Tests;

/// <summary>
/// The one rule of the characters a person does not see: what a name may not hold, and when a name shows nothing.
/// </summary>
public class HiddenTextTests
{
    [Theory]
    [InlineData("Autumn outreach", false)]
    [InlineData("\u00C1lvaro \u6771\u4EAC \uD83D\uDC69\u200D\uD83D\uDCBB", false)]
    [InlineData("\u0646\u0627\u0645\u0647\u200C\u0627\u06CC", false)]
    [InlineData("Autumn\toutreach", true)]
    [InlineData("Autumn\u001b[31m", true)]
    [InlineData("Autumn\u200B", true)]
    [InlineData("\u202Eoutreach", true)]
    [InlineData("Autumn\uDB40\uDC61", true)]
    public void A_control_or_a_format_character_is_hidden_and_a_joiner_is_not(string text, bool hidden) =>
        Assert.Equal(hidden, HiddenText.IsIn(text));

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData(" \t\u00A0\u3000", true)]
    [InlineData("\u200B\u2060\uFEFF", true)]
    [InlineData("\u200D", true)]
    [InlineData("\u001b", true)]
    [InlineData("\u3164\u115F\uFFA0", true)]
    [InlineData("\u2800\uFE0F\u034F", true)]
    [InlineData("\uDB40\uDC61\uDB40\uDD00", true)]
    [InlineData("\u200Ba", false)]
    [InlineData("-", false)]
    [InlineData("\u0301", false)]
    [InlineData("\uD83D\uDE80", false)]
    public void A_text_of_characters_nobody_sees_shows_nothing(string? text, bool nothing) =>
        Assert.Equal(nothing, HiddenText.IsAllOf(text));
}
