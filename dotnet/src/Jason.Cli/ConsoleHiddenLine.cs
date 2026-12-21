using System.Text;

namespace Jason.Cli;

/// <summary>
/// One line typed at the console and never shown: the keys are read without echo, so a value a person types or pastes,
/// a token as often as not, is on no screen, in no recording of one and in no scrollback.
/// </summary>
/// <remarks>
/// Enter ends the line, Backspace takes back the last character typed, and every other key that gives a control
/// character, an arrow or a function key among them, adds nothing: what is read is the text a person meant, and a pasted
/// line ends at its first line break as a typed one does. The prompt is the caller's to write, and so is the line break
/// the hidden Enter did not. Where keys cannot be read after all, standard input being no console though it is not
/// redirected, the line is read as standard input gives it, where no screen shows it either.
/// </remarks>
internal static class ConsoleHiddenLine
{
    public static string? Read()
    {
        try
        {
            return Hidden();
        }
        catch (InvalidOperationException)
        {
            return Console.In.ReadLine();
        }
    }

    private static string Hidden()
    {
        var line = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                return line.ToString();
            }

            if (key.Key == ConsoleKey.Backspace)
            {
                // A character outside the basic plane is two halves, and both go together.
                var take = line.Length >= 2 && char.IsLowSurrogate(line[^1]) && char.IsHighSurrogate(line[^2]) ? 2 : Math.Min(1, line.Length);
                line.Length -= take;
                continue;
            }

            if (key.KeyChar != '\0' && !char.IsControl(key.KeyChar))
            {
                line.Append(key.KeyChar);
            }
        }
    }
}
