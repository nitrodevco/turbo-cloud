using System.IO;

namespace Turbo.Main.Startup;

/// <summary>What <c>setup</c> says and asks: plain lines, not the log, which are read as they come.</summary>
internal sealed class SetupConsole(TextReader input, TextWriter output)
{
    public void Say(string line = "") => output.WriteLine(line);

    /// <summary>One answer; empty for a plain Enter, and when there is nobody to answer.</summary>
    public string Ask()
    {
        output.Write("> ");
        output.Flush();

        if (input.ReadLine() is { } answer)
            return answer.Trim();

        output.WriteLine();

        return string.Empty;
    }
}
