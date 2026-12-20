using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using Turbo.Primitives.Plugins.Content;

namespace Turbo.Tests.Support;

/// <summary>
/// The content plugins have installed, as a test says it: what the hotel reads of a section
/// without a plugin system around it (<see cref="IInstalledPluginContent"/>).
/// </summary>
internal sealed class InstalledContent : IInstalledPluginContent
{
    private static readonly JsonDocumentOptions FILE = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private readonly Dictionary<string, ImmutableArray<ContentItem>> _sections = new(
        StringComparer.Ordinal
    );

    public long Revision { get; private set; }

    /// <summary>How often a section was read: what is kept between reads is not read again.</summary>
    public int Reads { get; private set; }

    /// <summary>
    /// Installs a section's file (a JSON list of items, as a pack holds it) in place of what the
    /// section had; each item is under the key its <paramref name="keyMember"/> names.
    /// </summary>
    public void Install(string section, string file, string keyMember)
    {
        _sections[section] =
        [
            .. JsonNode
                .Parse(file, documentOptions: FILE)!
                .AsArray()
                .Select(x => new ContentItem(x![keyMember]!.GetValue<string>(), x.ToJsonString())),
        ];
        Revision++;
    }

    public Task<ImmutableArray<ContentItem>> ItemsAsync(string section, CancellationToken ct)
    {
        Reads++;

        return Task.FromResult(_sections.GetValueOrDefault(section, []));
    }
}
