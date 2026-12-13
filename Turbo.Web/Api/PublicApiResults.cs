using System;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace Turbo.Web.Api;

/// <summary>
/// The public API's answers as Habbo's gives them (observed on its API, 2026-12-13): JSON with a
/// weak <c>ETag</c> a caller may send back in <c>If-None-Match</c> for a 304,
/// <c>{"error":"not-found"}</c> for nothing found, and the <c>errors</c> list for an id or name
/// that cannot be one.
/// </summary>
internal static class PublicApiResults
{
    /// <summary>
    /// Written as Habbo writes it: a "+" in a time and a name's own letters as they are, not as
    /// <c>\u</c> escapes. The answers are JSON for a program, never markup a page shows as is.
    /// </summary>
    private static readonly JsonSerializerOptions JSON = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// <paramref name="value"/> as JSON under its entity tag, or a bare 304 when the caller's
    /// <c>If-None-Match</c> names that tag. The tag is of the body's length and hash, the shape of
    /// Habbo's (<c>W/"388-DwlA..."</c>); callers only send it back, so the hash need not be the same.
    /// </summary>
    public static IResult Json<T>(HttpContext http, T value)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(value, JSON);
        var hash = Convert.ToBase64String(SHA256.HashData(body), 0, 20).TrimEnd('=');
        var etag = string.Create(CultureInfo.InvariantCulture, $"W/\"{body.Length:x}-{hash}\"");

        http.Response.Headers.ETag = etag;

        var sent = http
            .Request.Headers.IfNoneMatch.SelectMany(x => (x ?? string.Empty).Split(','))
            .Select(x => x.Trim());

        return sent.Any(x => x == etag || x == "*")
            ? Results.StatusCode(StatusCodes.Status304NotModified)
            : Results.Bytes(body, "application/json; charset=utf-8");
    }

    public static IResult NotFound() => Results.Json(new { error = "not-found" }, statusCode: 404);

    /// <summary>A player id, a number here; anything else is answered as Habbo answers an id that is none.</summary>
    public static bool TryPlayerId(string id, out int playerId, out IResult invalid)
    {
        invalid = Results.Json(
            new
            {
                errors = new[]
                {
                    new
                    {
                        param = "id",
                        msg = "user.invalid_id",
                        value = id,
                    },
                },
            },
            statusCode: 404
        );

        return int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out playerId);
    }

    /// <summary>A room's and a group member's times: to the second, <c>2026-10-12T06:20:23.000+00:00</c>.</summary>
    public static string RoomTime(DateTime utc) =>
        utc.ToString("yyyy-MM-dd'T'HH:mm:ss'.000+00:00'", CultureInfo.InvariantCulture);

    /// <summary>A player's times, whose offset has no colon: <c>2018-08-01T20:09:16.000+0000</c>.</summary>
    public static string UserTime(DateTime utc) =>
        utc.ToString("yyyy-MM-dd'T'HH:mm:ss'.000+0000'", CultureInfo.InvariantCulture);
}
