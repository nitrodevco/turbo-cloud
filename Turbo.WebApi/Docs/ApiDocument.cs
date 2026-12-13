using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;

namespace Turbo.WebApi.Docs;

/// <summary>
/// The hotel's API document, an OpenAPI 3.1 description written from the routes that carry an
/// <see cref="ApiDoc"/>: each one's address and its parameters from its pattern, the rest from
/// what the route says of itself. Written at build time (<c>Turbo.Main api-docs</c>) and served
/// as a file, so it costs a running hotel nothing.
/// </summary>
public static class ApiDocument
{
    private const string OPEN_API_VERSION = "3.1.0";
    private const string JSON = "application/json";
    private const string INTEGER_CONSTRAINT = "int";

    private static readonly JsonSerializerOptions SCHEMA_JSON = new(JsonSerializerDefaults.Web)
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    /// <summary>How the document is written to its file: indented, so a change to it reads as a diff.</summary>
    public static readonly JsonSerializerOptions FILE_JSON = new()
    {
        WriteIndented = true,
        // A file a person reads: an apostrophe is written as one, not as \u0027.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// The document of the documented routes among <paramref name="endpoints"/>, in the order of
    /// their addresses, so two builds of the same routes write the same file.
    /// </summary>
    public static JsonObject Build(
        IEnumerable<RouteEndpoint> endpoints,
        string title,
        string version
    )
    {
        var paths = new SortedDictionary<string, JsonObject>(StringComparer.Ordinal);
        var schemas = new SortedDictionary<string, JsonNode>(StringComparer.Ordinal);
        var keys = new SortedDictionary<string, ApiDocKey>(StringComparer.Ordinal);
        var tags = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var endpoint in endpoints)
        {
            if (endpoint.Metadata.GetMetadata<ApiDoc>() is not { } doc)
                continue;

            var address = AddressOf(endpoint.RoutePattern);

            if (!paths.TryGetValue(address, out var path))
                paths[address] = path = [];

            tags.Add(doc.Tag);

            foreach (var key in doc.Keys)
                keys[key.Name] = key;

            var methods = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [];

            foreach (var method in methods)
                path[method.ToLowerInvariant()] = Operation(endpoint.RoutePattern, doc, schemas);
        }

        var document = new JsonObject
        {
            ["openapi"] = OPEN_API_VERSION,
            ["info"] = new JsonObject { ["title"] = title, ["version"] = version },
            ["tags"] = new JsonArray([.. tags.Select(x => new JsonObject { ["name"] = x })]),
            ["paths"] = new JsonObject(
                paths.Select(x => KeyValuePair.Create(x.Key, (JsonNode?)x.Value))
            ),
        };
        var components = new JsonObject();

        if (schemas.Count > 0)
            components["schemas"] = new JsonObject(
                schemas.Select(x => KeyValuePair.Create(x.Key, (JsonNode?)x.Value))
            );

        if (keys.Count > 0)
            components["securitySchemes"] = new JsonObject(
                keys.Values.Select(x =>
                    KeyValuePair.Create(
                        x.Name,
                        (JsonNode?)
                            new JsonObject
                            {
                                ["type"] = "apiKey",
                                ["in"] = "header",
                                ["name"] = x.Header,
                                ["description"] = x.Description,
                            }
                    )
                )
            );

        if (components.Count > 0)
            document["components"] = components;

        return document;
    }

    private static JsonObject Operation(
        RoutePattern pattern,
        ApiDoc doc,
        SortedDictionary<string, JsonNode> schemas
    )
    {
        var operation = new JsonObject
        {
            ["tags"] = new JsonArray(doc.Tag),
            ["summary"] = doc.Summary,
        };

        if (doc.Description is { } description)
            operation["description"] = description;

        var parameters = new JsonArray();

        foreach (var parameter in pattern.Parameters)
            parameters.Add(
                new JsonObject
                {
                    ["name"] = parameter.Name,
                    ["in"] = "path",
                    ["required"] = true,
                    ["schema"] = new JsonObject
                    {
                        ["type"] = parameter.ParameterPolicies.Any(x =>
                            x.Content == INTEGER_CONSTRAINT
                        )
                            ? "integer"
                            : "string",
                    },
                }
            );

        foreach (var parameter in doc.Parameters)
            parameters.Add(
                new JsonObject
                {
                    ["name"] = parameter.Name,
                    ["in"] = parameter.In == ApiDocParameterIn.Header ? "header" : "query",
                    ["required"] = parameter.Required,
                    ["description"] = parameter.Description,
                    ["schema"] = new JsonObject { ["type"] = "string" },
                }
            );

        if (parameters.Count > 0)
            operation["parameters"] = parameters;

        if (doc.Body is { } body)
            operation["requestBody"] = new JsonObject
            {
                ["required"] = true,
                ["content"] = Content(JSON, SchemaOf(body, schemas)),
            };

        var answer = new JsonObject { ["description"] = "The answer." };

        if (doc.Response is { } response)
            answer["content"] = Content(JSON, SchemaOf(response, schemas));
        else if (doc.ResponseContentType is { } contentType)
            answer["content"] = Content(contentType, new JsonObject { ["type"] = "string" });

        operation["responses"] = new JsonObject { ["200"] = answer };

        if (doc.Keys.Length > 0)
            operation["security"] = new JsonArray([
                .. doc.Keys.Select(x => new JsonObject { [x.Name] = new JsonArray() }),
            ]);

        return operation;
    }

    private static JsonObject Content(string contentType, JsonNode schema) =>
        new() { [contentType] = new JsonObject { ["schema"] = schema } };

    /// <summary>
    /// A reference to <paramref name="type"/>'s schema, which is kept once under its name; a list
    /// of a type is a list of references to it.
    /// </summary>
    private static JsonObject SchemaOf(Type type, SortedDictionary<string, JsonNode> schemas)
    {
        if (type.IsArray)
            return new JsonObject
            {
                ["type"] = "array",
                ["items"] = SchemaOf(type.GetElementType()!, schemas),
            };

        if (!schemas.ContainsKey(type.Name))
            schemas[type.Name] = SCHEMA_JSON.GetJsonSchemaAsNode(type);

        return new JsonObject { ["$ref"] = $"#/components/schemas/{type.Name}" };
    }

    /// <summary>A route's address as OpenAPI writes one: <c>{roomId:int}</c> and <c>{**path}</c> are <c>{roomId}</c> and <c>{path}</c>.</summary>
    private static string AddressOf(RoutePattern pattern) =>
        "/"
        + string.Join(
            '/',
            pattern.PathSegments.Select(segment =>
                string.Concat(
                    segment.Parts.Select(part =>
                        part switch
                        {
                            RoutePatternLiteralPart literal => literal.Content,
                            RoutePatternParameterPart parameter => $"{{{parameter.Name}}}",
                            RoutePatternSeparatorPart separator => separator.Content,
                            _ => string.Empty,
                        }
                    )
                )
            )
        );
}
