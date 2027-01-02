namespace Turbo.Tests.Support;

/// <summary>
/// The files of the documented example packs (<c>docs/examples</c>), embedded in the test
/// assembly as they are written, so what the docs show is what the tests install.
/// </summary>
internal static class ExampleFiles
{
    /// <summary>The text of one, by the name the test project embeds it under (<c>Achievements.achievements.json</c>).</summary>
    public static string Read(string name)
    {
        using var stream = typeof(ExampleFiles).Assembly.GetManifestResourceStream(
            "Examples." + name
        );
        using var reader = new StreamReader(
            stream ?? throw new InvalidOperationException($"No example file {name} is embedded.")
        );

        return reader.ReadToEnd();
    }
}
