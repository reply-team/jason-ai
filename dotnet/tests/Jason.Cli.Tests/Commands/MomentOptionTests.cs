using System.CommandLine;
using Jason.Cli.Commands;
using Jason.Contracts.Json;
using Jason.Runtime.Tests;

namespace Jason.Cli.Tests.Commands;

/// <summary>
/// The options that take a moment, as their help says it: how one is written, and what one with no offset means. The
/// sentence is written once, so no option is left saying less than the others.
/// </summary>
public class MomentOptionTests
{
    private static readonly string[] ReadAsUtc =
    [
        "jason approval approve --allow-expires-at",
        "jason approval set-standing --expires-at",
        "jason campaign activity --since",
        "jason campaign activity --until",
        "jason campaign activity-by-period --since",
        "jason campaign activity-by-period --until",
        "jason campaign list-contacts --since",
        "jason campaign list-contacts --until",
        "jason events backfill --from",
        "jason events backfill --to",
        "jason journal list --since",
        "jason reply count --since",
        "jason reply count --until",
        "jason reply record --message-at",
        "jason report list --since",
        "jason report submit --observed-at",
        "jason report submit --occurred-at",
        "jason workitem count --since",
        "jason workitem count --until",
        "jason workitem create --due-at",
        "jason workitem create --not-before",
        "jason workitem list --since",
        "jason workitem list --until",
        "jason workitem update --due-at",
        "jason workitem update --not-before",
        "jason workitem wait --until",
    ];

    private static readonly string[] RefusedWithoutAnOffset =
    [
        "jason logs --since",
        "jason subscription rewind --since",
    ];

    [Fact]
    public void Every_option_that_takes_a_moment_says_how_one_is_written_and_what_one_with_no_offset_means()
    {
        using var paths = new TempPaths();
        var options = Options(CliApp.BuildRootCommand(new CliEnvironment(TextWriter.Null, TextWriter.Null, paths.Paths)), "jason").ToList();

        Assert.Equal(ReadAsUtc, Ending(options, VerbOptions.MomentForm));
        Assert.Equal(RefusedWithoutAnOffset, Ending(options, VerbOptions.MomentWithOffsetForm));

        // And none says it in words of its own beside them.
        Assert.Equal(
            ReadAsUtc.Concat(RefusedWithoutAnOffset).Order(StringComparer.Ordinal),
            options.Where(option => option.Help.Contains("ISO-8601", StringComparison.Ordinal)).Select(option => option.Name).Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// An option of a date type is read by the command line library itself, by the machine's own culture and zone:
    /// <c>01/02/2027</c> is January to one machine and February to another. So a moment is taken as text.
    /// </summary>
    [Fact]
    public void No_option_or_argument_is_of_a_type_the_command_line_would_read_a_moment_into_itself()
    {
        using var paths = new TempPaths();
        var root = CliApp.BuildRootCommand(new CliEnvironment(TextWriter.Null, TextWriter.Null, paths.Paths));

        Assert.Empty(ReadByTheLibrary(root, "jason"));

        root.Subcommands.First().Options.Add(new Option<DateTimeOffset?>("--before"));
        root.Subcommands.First().Arguments.Add(new Argument<DateOnly[]>("days"));
        Assert.Equal(["--before", "days"], ReadByTheLibrary(root, "jason").Select(name => name.Split(' ')[^1]));
    }

    [Fact]
    public void The_two_sentences_show_a_moment_that_is_taken_and_say_which_of_the_two_holds()
    {
        Assert.True(IsoMoment.TryReadWithOffset(IsoMoment.Example, out _));
        Assert.Equal("ISO-8601, such as 2027-01-02T10:00:00Z; with no offset it is read as UTC.", VerbOptions.MomentForm);
        Assert.Equal("ISO-8601 with Z or an offset, such as 2027-01-02T10:00:00Z; with no offset it is refused.", VerbOptions.MomentWithOffsetForm);
    }

    private static IEnumerable<string> ReadByTheLibrary(Command command, string path) =>
        command.Options.Select(option => (option.Name, Type: option.ValueType))
            .Concat(command.Arguments.Select(argument => (argument.Name, Type: argument.ValueType)))
            .Where(taken => IsAMoment(taken.Type))
            .Select(taken => path + " " + taken.Name)
            .Concat(command.Subcommands.SelectMany(sub => ReadByTheLibrary(sub, path + " " + sub.Name)));

    private static bool IsAMoment(Type type) =>
        type == typeof(DateTimeOffset) || type == typeof(DateTime) || type == typeof(DateOnly) || type == typeof(TimeOnly)
            || (type.IsArray && IsAMoment(type.GetElementType()!))
            || type.GetGenericArguments().Any(IsAMoment);

    private static IEnumerable<string> Ending(IEnumerable<(string Name, string Help)> options, string sentence) =>
        options.Where(option => option.Help.EndsWith(sentence, StringComparison.Ordinal)).Select(option => option.Name).Order(StringComparer.Ordinal);

    private static IEnumerable<(string Name, string Help)> Options(Command command, string path) =>
        command.Options.Select(option => (path + " " + option.Name, option.Description ?? string.Empty))
            .Concat(command.Subcommands.SelectMany(sub => Options(sub, path + " " + sub.Name)));
}
