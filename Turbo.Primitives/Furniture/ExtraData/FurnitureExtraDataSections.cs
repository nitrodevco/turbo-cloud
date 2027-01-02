using System;
using System.Collections;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Microsoft.Extensions.Logging;

namespace Turbo.Primitives.Furniture.ExtraData;

/// <summary>
/// Reads a typed section from an item's extra data, falling back to the same section in the
/// furniture definition's extra data so a furniture type can carry a default for every item.
/// Every section record is read through here, so an unreadable section is always logged with
/// its name instead of silently turning into "absent". Sections are written through
/// <see cref="ToNode"/>; a definition's default through <see cref="ToDefinitionNode"/>.
/// </summary>
public static class FurnitureExtraDataSections
{
    /// <summary>
    /// Sections are written camelCase (<see cref="ToNode"/>), while definition defaults and
    /// older rows may be PascalCase; names are matched ignoring case so both read.
    /// </summary>
    private static readonly JsonSerializerOptions OPTIONS = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private static readonly JsonSerializerOptions WRITE_OPTIONS = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <summary>
    /// A section as item extra data stores it, camelCase: the room's extra data writes every
    /// section this way, and so does anything else that writes one (the Morningstar import).
    /// </summary>
    public static JsonNode? ToNode<TSection>(TSection section) =>
        JsonSerializer.SerializeToNode(section, WRITE_OPTIONS);

    /// <summary>
    /// A section as a definition's extra data holds it, camelCase and with only what differs from
    /// the record's own defaults: a vending machine that animates says nothing of it, a reward
    /// of weight 1 no weight. Two sections that read the same are written the same, however each
    /// was spelled, so a pack's section and the hotel's can be compared as text.
    /// </summary>
    public static JsonObject ToDefinitionNode<TSection>(TSection section)
        where TSection : class =>
        JsonSerializer.SerializeToNode(section, DEFINITION_OPTIONS) as JsonObject ?? [];

    /// <summary>
    /// What <see cref="ToDefinitionNode"/> writes with: a member is left out when it holds what
    /// a new record of its type holds, and one that is worked out from the others (no setter)
    /// always.
    /// </summary>
    private static readonly JsonSerializerOptions DEFINITION_OPTIONS = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { OnlyWhatDiffers } },
    };

    private static void OnlyWhatDiffers(JsonTypeInfo info)
    {
        if (info.Kind != JsonTypeInfoKind.Object || info.CreateObject is not { } create)
            return;

        var fresh = create();

        foreach (var property in info.Properties)
        {
            if (property.Set is null || property.Get is not { } get)
            {
                property.ShouldSerialize = static (_, _) => false;

                continue;
            }

            var standard = get(fresh);

            property.ShouldSerialize = (_, value) => !Same(value, standard);
        }
    }

    /// <summary>Equal, or two lists with nothing in them: an empty list read from JSON is not the one a record starts with.</summary>
    private static bool Same(object? value, object? standard) =>
        Equals(value, standard) || (IsEmpty(value) && IsEmpty(standard));

    private static bool IsEmpty(object? value) =>
        value is ICollection list
        && (
            // An immutable array nothing was ever put in can't be counted.
            (
                value.GetType().IsValueType
                && Equals(value, Activator.CreateInstance(value.GetType()))
            )
            || list.Count == 0
        );

    public static TSection? Read<TSection>(
        IExtraData itemExtraData,
        string? definitionExtraData,
        string section,
        ILogger logger
    )
        where TSection : class
    {
        if (itemExtraData.TryGetSection(section, out var element))
        {
            var stored = Deserialize<TSection>(element, section, logger);

            if (stored is not null)
                return stored;
        }

        return ReadDefinition<TSection>(definitionExtraData, section, logger);
    }

    /// <summary>Reads a definition's default section without an item-level override.</summary>
    public static TSection? ReadDefinition<TSection>(
        string? definitionExtraData,
        string section,
        ILogger logger
    )
        where TSection : class
    {
        if (string.IsNullOrWhiteSpace(definitionExtraData))
            return null;

        try
        {
            using var document = JsonDocument.Parse(definitionExtraData);

            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                logger.LogWarning(
                    "Definition extra data is not a JSON object; section {Section} ignored",
                    section
                );
                return null;
            }

            return document.RootElement.TryGetProperty(section, out var property)
                ? Deserialize<TSection>(property, section, logger)
                : null;
        }
        catch (JsonException ex)
        {
            logger.LogWarning(
                ex,
                "Definition extra data is not valid JSON; section {Section} ignored",
                section
            );

            return null;
        }
    }

    /// <summary>A section only items carry (no per-type default in the definition).</summary>
    public static TSection? Read<TSection>(IExtraData itemExtraData, string section, ILogger logger)
        where TSection : class => Read<TSection>(itemExtraData, null, section, logger);

    private static TSection? Deserialize<TSection>(
        JsonElement element,
        string section,
        ILogger logger
    )
        where TSection : class
    {
        try
        {
            return element.Deserialize<TSection>(OPTIONS);
        }
        catch (JsonException ex)
        {
            logger.LogWarning(
                ex,
                "Extra data section {Section} does not fit {SectionType}; ignored",
                section,
                typeof(TSection).Name
            );

            return null;
        }
    }
}
