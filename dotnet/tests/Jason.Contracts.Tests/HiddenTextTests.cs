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
    [InlineData("b\uFE0F@\u034Fexample.com\u3164", "b@example.com")]
    [InlineData("b\u2800@example.com\uDB40\uDD00", "b@example.com")]
    [InlineData("b\u0080@example\u009F.com", "b@example.com")]
    [InlineData("b\u0085@example.com", "b@example.com")]
    [InlineData("\u0646\u200C\u0627", "\u0646\u200C\u0627")]
    [InlineData("\u0646\u200B\u200C\u0627", "\u0646\u200C\u0627")]
    [InlineData("\u0646\u200C\u200B\u0627", "\u0646\u200C\u0627")]
    [InlineData("\u0646\uFE0F\u200C\u0085\u0627", "\u0646\u200C\u0627")]
    [InlineData("\u0646\u200C\u200C\u0627", "\u0646\u200C\u0627")]
    [InlineData("\u0646\u200C\u200D\u0627", "\u0646\u200D\u0627")]
    [InlineData("\u0438\u200C\u0432", "\u0438\u200C\u0432")]
    [InlineData("\u0646\u200Ca", "\u0646a")]
    [InlineData("a\u200C\u0646", "a\u0646")]
    [InlineData("\u0646\u200C", "\u0646")]
    [InlineData("\u0646\u200C\u2800", "\u0646")]
    [InlineData("\u0646\u200C\u00A0", "\u0646\u00A0")]
    [InlineData("\u200B\u00A0\u200C\u0439", "\u00A0\u0439")]
    [InlineData("\u0915\u094D\u200D@example.com", "\u0915\u094D@example.com")]
    [InlineData("\u200C\u200D", "")]
    [InlineData("a\nb\u200B", "a\nb")]
    public void The_marks_are_taken_out_and_a_joiner_stays_only_between_two_characters_outside_ascii(string text, string left)
    {
        Assert.Equal(left, HiddenText.TakenOutOf(text));
        Assert.Equal(left, HiddenText.TakenOutOf(left));
    }

    /// <summary>
    /// The two halves of this rule know the same characters: every one a name shows nothing by, white space and ASCII's own
    /// control characters aside, is taken out of an ASCII address wherever it stands, so none is left that makes the address
    /// another one; and every other character stays. Both halves read one list, so a character lost from it is seen by the
    /// number alone: a runtime that knows a newer Unicode may count a few more format characters, and the number is then
    /// written again by whoever has looked at which.
    /// </summary>
    [Fact]
    public void Every_character_that_shows_nothing_is_taken_out_of_an_ascii_text_and_no_other_is()
    {
        var (taken, wrong) = (0, new List<string>());
        foreach (var rune in Enumerable.Range(0, 0x110000).Where(Rune.IsValid).Select(value => new Rune(value)))
        {
            var unseen = !rune.IsAscii && HiddenText.IsAllOf(rune.ToString()) && (!Rune.IsWhiteSpace(rune) || Rune.IsControl(rune));
            taken += unseen ? 1 : 0;
            foreach (var text in new[] { $"{rune}b@example.com", $"b{rune}@example.com", $"b@example.com{rune}" })
            {
                if (HiddenText.TakenOutOf(text) != (unseen ? "b@example.com" : text))
                {
                    wrong.Add($"U+{rune.Value:X4}");
                }
            }
        }

        Assert.True(wrong.Count == 0, $"{wrong.Count} text(s) kept a character that shows nothing or lost one that shows: {string.Join(' ', wrong.Distinct().Take(20))}");
        Assert.Equal(470, taken);
    }
}
