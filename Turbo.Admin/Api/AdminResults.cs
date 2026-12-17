using System;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Turbo.Admin.Api.Contracts;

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
