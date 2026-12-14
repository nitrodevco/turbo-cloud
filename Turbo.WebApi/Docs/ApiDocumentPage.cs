using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Turbo.WebApi.Docs;

/// <summary>
/// The hotel's API document as a page a person reads: every route of <see cref="ApiDocument"/>'s
/// document under its group, with its parameters, the fields of its answer and the key it asks
/// for. Written from the document itself, so the page and the JSON never say different things,
/// and as one file with its style inside and no script, so it is served as it is.
/// </summary>
public static class ApiDocumentPage
{
    private const string SCHEMA_REF = "#/components/schemas/";
    private const string NULL = "null";

    /// <summary>How deep a field's own fields are listed; a type that holds itself stops there.</summary>
    private const int FIELD_DEPTH = 6;

    private const string STYLE = """
        :root {
          color-scheme: light dark;
          --page: #f6f7f9; --card: #fff; --line: #dfe3e8; --text: #1c2430; --soft: #5b6675;
          --code: #eef1f5; --link: #1f5fbf;
          --get: #1a7f4b; --post: #1f5fbf; --put: #a15c00; --delete: #b3261e; --other: #5b6675;
        }
        @media (prefers-color-scheme: dark) {
          :root {
            --page: #12161c; --card: #1a2029; --line: #2c3542; --text: #e4e9f0; --soft: #9aa6b5;
            --code: #232b36; --link: #7fb0ff;
            --get: #5fd39a; --post: #7fb0ff; --put: #f0b45c; --delete: #ff8f87; --other: #9aa6b5;
          }
        }
        * { box-sizing: border-box; }
        body {
          margin: 0; background: var(--page); color: var(--text);
          font: 15px/1.55 system-ui, -apple-system, "Segoe UI", Roboto, sans-serif;
        }
        main { max-width: 980px; margin: 0 auto; padding: 32px 20px 64px; }
        h1 { margin: 0; font-size: 28px; line-height: 1.2; }
        h2 { margin: 44px 0 12px; font-size: 20px; }
        h3 { margin: 0; font-size: 15px; font-weight: 600; overflow-wrap: anywhere; }
        h4 {
          margin: 16px 0 6px; font-size: 12px; letter-spacing: .06em; text-transform: uppercase;
          color: var(--soft);
        }
        p { margin: 8px 0 0; }
        a { color: var(--link); text-decoration: none; }
        a:hover { text-decoration: underline; }
        code, .address { font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace; font-size: 13px; }
        code { background: var(--code); border-radius: 4px; padding: 1px 5px; }
        .soft { color: var(--soft); }
        nav { display: flex; flex-wrap: wrap; gap: 8px; margin-top: 20px; }
        nav a {
          border: 1px solid var(--line); border-radius: 999px; background: var(--card);
          padding: 3px 12px; font-size: 13px;
        }
        article {
          background: var(--card); border: 1px solid var(--line); border-radius: 8px;
          padding: 14px 16px; margin-top: 12px;
        }
        .method {
          display: inline-block; min-width: 58px; margin-right: 8px; padding: 1px 6px;
          border: 1px solid currentColor; border-radius: 4px; text-align: center;
          font-size: 12px; font-weight: 700; color: var(--other);
        }
        .get { color: var(--get); } .post { color: var(--post); }
        .put { color: var(--put); } .delete { color: var(--delete); }
        .scroll { overflow-x: auto; }
        table { width: 100%; border-collapse: collapse; font-size: 14px; }
        th, td { padding: 5px 12px 5px 0; border-top: 1px solid var(--line); text-align: left; vertical-align: top; }
        th { border-top: 0; font-size: 12px; font-weight: 600; color: var(--soft); }
        td:first-child { white-space: nowrap; }
        th:first-child { width: 38%; }
        th:last-child { width: 34%; }
        """;

    /// <summary>The page's file beside the document's: <c>api-docs.json</c>'s is <c>api-docs.html</c>.</summary>
    public static string FileOf(string documentFile) => Path.ChangeExtension(documentFile, ".html");

    /// <summary>The page of <paramref name="document"/>, a document <see cref="ApiDocument.Build"/> wrote.</summary>
    public static string Render(JsonObject document)
    {
        var info = document["info"]?.AsObject();
        var title = Text(info?["title"]);
        var schemas = document["components"]?["schemas"]?.AsObject() ?? [];
        var keys = document["components"]?["securitySchemes"]?.AsObject() ?? [];
        var operations = OperationsOf(document);
        var tags = (document["tags"]?.AsArray() ?? []).Select(x => Text(x?["name"])).ToArray();
        var page = new StringBuilder();

        page.Append("<!doctype html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\">\n")
            .Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n")
            .Append("<title>")
            .Append(Html(title))
            .Append("</title>\n<style>\n")
            .Append(STYLE)
            .Append("\n</style>\n</head>\n<body>\n<main>\n<header>\n<h1>")
            .Append(Html(title))
            .Append("</h1>\n<p class=\"soft\">Version ")
            .Append(Html(Text(info?["version"])))
            .Append(" &middot; ")
            .Append(operations.Count)
            .Append(operations.Count == 1 ? " route" : " routes")
            .Append(" &middot; OpenAPI ")
            .Append(Html(Text(document["openapi"])))
            .Append("</p>\n<p>This address answers the same routes as an OpenAPI document (JSON) ")
            .Append("to a caller that does not ask for a page.</p>\n<nav>\n");

        foreach (var tag in tags)
            Link(page, Anchor("group", tag), tag).Append('\n');

        if (keys.Count > 0)
            Link(page, "keys", "Keys").Append('\n');

        if (schemas.Count > 0)
            Link(page, "answers", "Answers").Append('\n');

        page.Append("</nav>\n</header>\n");

        foreach (var tag in tags)
        {
            page.Append("<section id=\"")
                .Append(Html(Anchor("group", tag)))
                .Append("\">\n<h2>")
                .Append(Html(tag))
                .Append("</h2>\n");

            foreach (var operation in operations.Where(x => x.Tag == tag))
                Operation(page, operation, keys);

            page.Append("</section>\n");
        }

        if (keys.Count > 0)
            Keys(page, keys);

        if (schemas.Count > 0)
        {
            page.Append("<section id=\"answers\">\n<h2>Answers</h2>\n");

            foreach (var (name, schema) in schemas)
            {
                page.Append("<article id=\"")
                    .Append(Html(Anchor("answer", name)))
                    .Append("\">\n<h3 class=\"address\">")
                    .Append(Html(name))
                    .Append("</h3>\n");
                Fields(page, schema, schema);
                page.Append("</article>\n");
            }

            page.Append("</section>\n");
        }

        return page.Append("</main>\n</body>\n</html>\n").ToString();
    }

    /// <summary>Every method of every address, in the document's order, under its first tag.</summary>
    private static List<(string Tag, string Method, string Address, JsonObject Body)> OperationsOf(
        JsonObject document
    )
    {
        var operations = new List<(string, string, string, JsonObject)>();

        foreach (var (address, methods) in document["paths"]?.AsObject() ?? [])
        foreach (var (method, operation) in methods?.AsObject() ?? [])
        {
            if (operation is not JsonObject body)
                continue;

            operations.Add((Text(body["tags"]?[0]), method, address, body));
        }

        return operations;
    }

    private static void Operation(
        StringBuilder page,
        (string Tag, string Method, string Address, JsonObject Body) operation,
        JsonObject keys
    )
    {
        var body = operation.Body;

        page.Append("<article>\n<h3><span class=\"method ")
            .Append(Html(operation.Method))
            .Append("\">")
            .Append(Html(operation.Method.ToUpperInvariant()))
            .Append("</span><span class=\"address\">")
            .Append(Html(operation.Address))
            .Append("</span></h3>\n<p>")
            .Append(Html(Text(body["summary"])))
            .Append("</p>\n");

        if (body["description"] is { } description)
            page.Append("<p class=\"soft\">").Append(Html(Text(description))).Append("</p>\n");

        if (body["parameters"] is JsonArray { Count: > 0 } parameters)
        {
            page.Append("<h4>Parameters</h4>\n<div class=\"scroll\"><table>\n")
                .Append("<tr><th>Name</th><th>In</th><th>Type</th><th></th></tr>\n");

            foreach (var parameter in parameters)
            {
                var required = parameter?["required"]?.GetValue<bool>() ?? false;

                page.Append("<tr><td><code>")
                    .Append(Html(Text(parameter?["name"])))
                    .Append("</code></td><td>")
                    .Append(Html(Text(parameter?["in"])))
                    .Append("</td><td>")
                    .Append(TypeOf(parameter?["schema"], parameter?["schema"]))
                    .Append(required ? string.Empty : ", optional")
                    .Append("</td><td>")
                    .Append(Html(Text(parameter?["description"])))
                    .Append("</td></tr>\n");
            }

            page.Append("</table></div>\n");
        }

        Content(page, "Body", body["requestBody"]?["content"]);
        Content(page, "Answers", body["responses"]?["200"]?["content"]);

        if (body["security"] is JsonArray { Count: > 0 } security)
        {
            page.Append("<h4>Key</h4>\n<p>");

            var first = true;

            foreach (var name in security.SelectMany(x => x?.AsObject().Select(y => y.Key) ?? []))
            {
                page.Append(first ? string.Empty : " or ")
                    .Append("<a href=\"#keys\"><code>")
                    .Append(
                        Html(Text(keys[name]?["name"]) is { Length: > 0 } header ? header : name)
                    )
                    .Append("</code></a>");
                first = false;
            }

            page.Append("</p>\n");
        }

        page.Append("</article>\n");
    }

    /// <summary>What a body or an answer is sent as, and its type: <c>application/json</c>, a list of <c>PublicApiBadge</c>.</summary>
    private static void Content(StringBuilder page, string heading, JsonNode? content)
    {
        if (content is not JsonObject { Count: > 0 } types)
            return;

        page.Append("<h4>").Append(heading).Append("</h4>\n");

        foreach (var (contentType, value) in types)
            page.Append("<p><code>")
                .Append(Html(contentType))
                .Append("</code> ")
                .Append(TypeOf(value?["schema"], value?["schema"]))
                .Append("</p>\n");
    }

    private static void Keys(StringBuilder page, JsonObject keys)
    {
        page.Append(
                "<section id=\"keys\">\n<h2>Keys</h2>\n<article>\n<div class=\"scroll\"><table>\n"
            )
            .Append("<tr><th>Header</th><th>Name</th><th></th></tr>\n");

        foreach (var (name, key) in keys)
            page.Append("<tr><td><code>")
                .Append(Html(Text(key?["name"])))
                .Append("</code></td><td>")
                .Append(Html(name))
                .Append("</td><td>")
                .Append(Html(Text(key?["description"])))
                .Append("</td></tr>\n");

        page.Append("</table></div>\n</article>\n</section>\n");
    }

    /// <summary>A type's fields as a table, a field's own fields under it by their full name: <c>selectedBadges[].code</c>.</summary>
    private static void Fields(StringBuilder page, JsonNode? schema, JsonNode? root)
    {
        var rows = new StringBuilder();

        FieldRows(rows, schema, root, string.Empty, FIELD_DEPTH);

        if (rows.Length == 0)
        {
            page.Append("<p>").Append(TypeOf(schema, root)).Append("</p>\n");
            return;
        }

        page.Append("<div class=\"scroll\"><table>\n<tr><th>Field</th><th>Type</th></tr>\n")
            .Append(rows)
            .Append("</table></div>\n");
    }

    private static void FieldRows(
        StringBuilder rows,
        JsonNode? schema,
        JsonNode? root,
        string prefix,
        int depth
    )
    {
        // A list's fields are its items': the rows of selectedBadges are selectedBadges[].code.
        while (Resolve(schema, root) is JsonObject list && list["items"] is { } items)
        {
            schema = items;
            prefix = prefix.Length == 0 ? prefix : $"{prefix[..^1]}[].";
        }

        if (depth == 0 || Resolve(schema, root)?["properties"] is not JsonObject properties)
            return;

        var required = (Resolve(schema, root)?["required"]?.AsArray() ?? [])
            .Select(Text)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var (name, field) in properties)
        {
            rows.Append("<tr><td><code>")
                .Append(Html(prefix + name))
                .Append("</code></td><td>")
                .Append(TypeOf(field, root))
                .Append(required.Contains(name) ? string.Empty : ", optional")
                .Append("</td></tr>\n");

            // A named type's fields are listed once, under its own name.
            if (!IsNamed(field))
                FieldRows(rows, field, root, $"{prefix}{name}.", depth - 1);
        }
    }

    /// <summary>
    /// A type as a person reads it, already HTML: <c>text</c>, <c>number or null</c>, a list of a
    /// linked <c>PublicApiBadge</c>. <paramref name="root"/> is the type a reference inside it
    /// starts from.
    /// </summary>
    private static string TypeOf(JsonNode? schema, JsonNode? root)
    {
        if (schema is JsonObject named && IsNamed(named))
        {
            var name = Text(named["$ref"])[SCHEMA_REF.Length..];

            return $"<a href=\"#{Html(Anchor("answer", name))}\">{Html(name)}</a>";
        }

        if (Resolve(schema, root) is not JsonObject resolved)
            return "anything";

        var types = resolved["type"] switch
        {
            JsonArray several => [.. several.Select(Text)],
            { } one => [Text(one)],
            _ => Array.Empty<string>(),
        };
        var nullable = types.Contains(NULL) ? " or null" : string.Empty;
        string[] kinds = [.. types.Where(x => x != NULL)];

        // A number the hotel also reads from text is written as a number.
        if (kinds.Contains("integer"))
            return "integer" + nullable;

        if (kinds.Contains("number"))
            return "number" + nullable;

        return kinds switch
        {
            ["array"] => "list of " + TypeOf(resolved["items"], root) + nullable,
            ["string"] => "text" + nullable,
            ["boolean"] => "true or false" + nullable,
            ["object"] => "object" + nullable,
            [] => "anything",
            _ => Html(string.Join(" or ", kinds)) + nullable,
        };
    }

    private static bool IsNamed(JsonNode? schema) =>
        schema is JsonObject value
        && Text(value["$ref"]).StartsWith(SCHEMA_REF, StringComparison.Ordinal);

    /// <summary>
    /// The schema a reference inside a type points at (<c>#/properties/roomItemData/items</c>, how
    /// the schema writer names a type it has already written), or the schema itself.
    /// </summary>
    private static JsonNode? Resolve(JsonNode? schema, JsonNode? root)
    {
        for (var hops = 0; hops < FIELD_DEPTH; hops++)
        {
            if (
                schema is not JsonObject value
                || Text(value["$ref"]) is not { Length: > 0 } pointer
            )
                return schema;

            if (!pointer.StartsWith("#/", StringComparison.Ordinal) || IsNamed(value))
                return null;

            schema = root;

            foreach (var step in pointer[2..].Split('/'))
                schema = schema switch
                {
                    JsonObject inside => inside[step.Replace("~1", "/").Replace("~0", "~")],
                    JsonArray inside
                        when int.TryParse(step, out var index) && index < inside.Count => inside[
                        index
                    ],
                    _ => null,
                };
        }

        return null;
    }

    private static StringBuilder Link(StringBuilder page, string anchor, string text) =>
        page.Append("<a href=\"#")
            .Append(Html(anchor))
            .Append("\">")
            .Append(Html(text))
            .Append("</a>");

    /// <summary>An address inside the page: <c>group-wired-variables</c>.</summary>
    private static string Anchor(string kind, string name) =>
        $"{kind}-{string.Concat(name.Select(x => char.IsAsciiLetterOrDigit(x) ? char.ToLowerInvariant(x) : '-'))}";

    private static string Text(JsonNode? node) =>
        node is JsonValue value && value.GetValueKind() == JsonValueKind.String
            ? value.GetValue<string>()
            : node?.ToJsonString() ?? string.Empty;

    private static string Html(string text) => HtmlEncoder.Default.Encode(text);
}
