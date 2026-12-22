using System.Text;

namespace Jason.Contracts.Tests;

/// <summary>
/// The one rule of the characters a person does not see: what a name may not hold, when a name shows nothing, and what an
/// address is compared without.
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

    [Theory]
    [InlineData("b@example.com", "b@example.com")]
    [InlineData("\u200Bb\u00AD@\u2060example\uFEFF.com\u202C", "b@example.com")]
    [InlineData("b\u200D@example.com", "b@example.com")]
    [InlineData("\u0646\u200C\u0627", "\u0646\u200C\u0627")]
    [InlineData("\u0646\u200B\u200C\u0627", "\u0646\u200C\u0627")]
    [InlineData("\u0646\u200C\u200B\u0627", "\u0646\u0627")]
    [InlineData("\u0646\u200Ca", "\u0646a")]
    [InlineData("\u0646\u200C", "\u0646")]
    [InlineData("a\nb\u200B", "a\nb")]
    public void The_marks_are_taken_out_and_a_joiner_stays_only_where_a_script_spells_with_it(string text, string left)
    {
        Assert.Equal(left, HiddenText.TakenOutOf(text));
        Assert.Equal(left, HiddenText.TakenOutOf(left));
    }

    /// <summary>Every format character, by the category itself, is taken out of an ASCII address, so none is left that makes it another one.</summary>
    [Fact]
    public void No_format_character_of_unicode_survives_in_an_ascii_text()
    {
        var formats = Enumerable.Range(0, 0x110000)
            .Where(Rune.IsValid)
            .Select(value => new Rune(value))
            .Where(rune => Rune.GetUnicodeCategory(rune) == System.Globalization.UnicodeCategory.Format)
            .ToList();

        Assert.True(formats.Count > 100);
        Assert.All(formats, rune => Assert.Equal("b@example.com", HiddenText.TakenOutOf($"b{rune}@example.com")));
    }
}
