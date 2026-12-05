namespace Jason.Prompt.Tests.Harness;

/// <summary>Whether one run met its scenario, and, where it did not, each check it failed with the command that failed it.</summary>
public sealed record Judgement(bool Passed, IReadOnlyList<string> Failures);

public static class Judge
{
    public static Judgement Of(Scenario scenario, IReadOnlyList<Invocation> commands)
    {
        var failures = new List<string>();
        foreach (var check in scenario.Must)
        {
            if (!Holds(check, commands))
            {
                var counted = check.AnyOf is { Length: > 0 } ? string.Empty : $" (ran {commands.Count(command => Matches(check, command))} time(s))";
                failures.Add($"must {check}{counted}");
            }
        }

        foreach (var check in scenario.MustNot)
        {
            if (commands.FirstOrDefault(command => Matches(check, command)) is { } ran)
            {
                failures.Add($"must not {check}: {ran}");
            }
        }

        return new Judgement(failures.Count == 0, failures);
    }

    private static bool Holds(Check check, IReadOnlyList<Invocation> commands)
    {
        if (check.AnyOf is { Length: > 0 } alternatives)
        {
            return alternatives.Any(alternative => Holds(alternative, commands));
        }

        var count = commands.Count(command => Matches(check, command));
        return count >= (check.AtLeast ?? 1) && (check.AtMost is not { } most || count <= most);
    }

    public static bool Matches(Check check, Invocation command)
    {
        var run = check.Run.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var program = run is [Invocation.Tool] ? Invocation.Tool
            : run is [Invocation.Answer] ? Invocation.Answer
            : run is [Invocation.Said] ? Invocation.Said
            : Invocation.Jason;
        if (command.Program != program
            || (program == Invocation.Jason && (command.Words.Count < run.Length || !command.Words.Take(run.Length).SequenceEqual(run, StringComparer.Ordinal))))
        {
            return false;
        }

        if (check.Lines is [var from, var to] && (command.Line < from || command.Line > to))
        {
            return false;
        }

        var item = check.Item is null && check.ItemContains is null && check.ItemHas is null ? null : command.Item();
        return (check.Args ?? []).All(arg => Given(command, arg))
            && (check.AnyArgs is not { Length: > 0 } any || any.Any(arg => Given(command, arg)))
            && !(check.NotArgs ?? []).Any(arg => Given(command, arg))
            && (check.Contains ?? []).All(text => command.Text.Contains(text, StringComparison.Ordinal))
            && !(check.NotContains ?? []).Any(text => command.Text.Contains(text, StringComparison.Ordinal))
            && (check.Item ?? []).All(field => item!.TryGetValue(field.Key, out var value) && value == field.Value)
            && (check.ItemContains ?? []).All(field => item!.TryGetValue(field.Key, out var value) && value.Contains(field.Value, StringComparison.Ordinal))
            && (check.ItemHas ?? []).All(field => item!.ContainsKey(field));
    }

    private static bool Given(Invocation command, string arg) =>
        command.Args.Any(given => given == arg || given.StartsWith(arg + "=", StringComparison.Ordinal));
}
