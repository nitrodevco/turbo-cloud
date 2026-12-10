namespace Turbo.Runtime.Secrets;

/// <summary>
/// Where a <see cref="SecretSealer"/>'s key comes from: <paramref name="Configured"/> (the value of
/// the option named <paramref name="Setting"/>) when set, or else the file
/// <paramref name="FileName"/> in <paramref name="Folder"/>, made once.
/// </summary>
public sealed record SecretKeySource(
    string Configured,
    string Setting,
    string Folder,
    string FileName
);
