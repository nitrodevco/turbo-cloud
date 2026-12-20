using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Turbo.Admin.Api.Contracts;
using Turbo.Primitives.Gamedata.Snapshots;

namespace Turbo.Admin.Api;

/// <summary>Answers shared by the endpoints.</summary>
internal static class AdminResults
{
    public const string SIGN_IN_POLICY = "sign-in";

    /// <summary>The rate limit of the two routes a client build calls with the build token.</summary>
    public const string CLIENT_BUILD_POLICY = "client-build";

    /// <summary>
    /// A passkey ceremony for the browser: its id, and the WebAuthn options exactly as the Fido2
    /// library serialized them (base64url binary, the spec's own names), for
    /// <c>PublicKeyCredential.parseCreationOptionsFromJSON</c> and friends.
    /// </summary>
    public static IResult Ceremony(string ceremonyId, string optionsJson) =>
        Results.Text(
            new JsonObject
            {
                ["ceremonyId"] = ceremonyId,
                ["options"] = JsonNode.Parse(optionsJson),
            }.ToJsonString(),
            "application/json"
        );

    public static IResult Error(int status, string message) =>
        Results.Json(new ErrorResponse(message), statusCode: status);

    /// <summary>A row that was added or changed: its id.</summary>
    public static IResult Saved(int id) => Results.Ok(new { id });

    /// <summary>A row that was deleted, or 404 when there was none.</summary>
    public static IResult Removed(bool removed) =>
        removed ? Results.NoContent() : Results.NotFound();

    /// <summary>Starts an asset job and answers it; 409 while another runs.</summary>
    public static IResult StartJob(Func<AssetJobSnapshot> start)
    {
        try
        {
            return Results.Ok(AssetJobResponse.From(start()));
        }
        catch (InvalidOperationException ex)
        {
            return Error(StatusCodes.Status409Conflict, ex.Message);
        }
    }

    /// <summary>Starts the job taking in the pictures a request names; 400 when it names none.</summary>
    public static IResult StartPictures(
        HabboPicturesRequest request,
        Func<IReadOnlyCollection<string>, AssetJobSnapshot> start
    )
    {
        var names = (request.Names ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();

        return names.Count == 0
            ? Error(StatusCodes.Status400BadRequest, "Name the pictures.")
            : StartJob(() => start(names));
    }

    /// <summary>An image a comparison names, a PNG or by its <paramref name="name"/> a GIF; 404 when that side has none.</summary>
    public static IResult Image(byte[]? image, string name) =>
        image is null
            ? Error(StatusCodes.Status404NotFound, "There is no such image on that side.")
            : Results.File(
                image,
                name.EndsWith(".gif", StringComparison.OrdinalIgnoreCase)
                    ? "image/gif"
                    : "image/png"
            );
}
