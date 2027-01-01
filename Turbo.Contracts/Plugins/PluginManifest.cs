using System.Collections.Generic;

namespace Turbo.Contracts.Plugins;

public sealed class PluginManifest
{
    public required string Name { get; init; }
    public required string Key { get; init; }
    public required string Version { get; init; }
    public required string Author { get; init; }

    /// <summary>
    /// Its server code: globs of the C# files the server compiles it from, relative to its folder
    /// (<c>*</c> and <c>?</c> within a name, <c>**</c> any folders); <c>server/**/*.cs</c> when
    /// it names none. A plugin with no source file is a <b>data plugin</b>: its folder's files only
    /// (<c>wwwroot/</c>, <c>gamedata/</c>, <c>theme.json</c>, <c>chatstyles/</c>,
    /// <c>content/</c>), loaded, listed and unloaded as any other, and running no code
    /// (<c>docs/plugin-data.md</c>, <c>docs/plugin-loading.md</c>, <c>docs/packs.md</c>).
    /// </summary>
    public List<string>? Sources { get; init; }
    public List<PluginDependency> Dependencies { get; init; } = [];
    public string? TablePrefix { get; init; }
    public bool? ExplicitlyNoTablePrefix { get; init; }

    /// <summary>
    /// The <see cref="PluginApi.VERSION"/> the plugin was built for. A server with another one
    /// refuses to install it; a plugin that does not say is installed as before.
    /// </summary>
    public int? ApiVersion { get; init; }

    /// <summary>
    /// That its server code is loaded once, as the server starts, and kept until the server stops:
    /// a new plugin or changed code starts as the server restarts, while the rest (its client half,
    /// texts, settings, turning it off and on) applies at once as any plugin's does. A plugin whose
    /// code declares Orleans grains of its own has to set it, as Orleans takes grain types only as
    /// the server starts; without it such code is refused (<c>docs/plugin-loading.md</c>, "Plugins
    /// That Require a Restart").
    /// </summary>
    public bool RequiresRestart { get; init; }

    /// <summary>
    /// That it asks language models (<c>Turbo.Contracts.Ai.IAi</c>) and what for, as the hotel's
    /// owner reads it before allowing it (<c>Turbo:Ai:Plugins</c>, <c>docs/ai-sdk.md</c>). A plugin
    /// without it can't use models.
    /// </summary>
    public PluginAiUse? Ai { get; init; }
}

/// <summary>A plugin's use of language models, from its manifest's <c>"ai"</c>.</summary>
public sealed class PluginAiUse
{
    /// <summary>What it asks models for, in a sentence for the hotel's owner.</summary>
    public required string Purpose { get; init; }
}
