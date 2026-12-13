using System;
using System.Collections.Immutable;

namespace Turbo.WebApi.Docs;

/// <summary>
/// What the hotel's API document (<see cref="ApiDocument"/>) says of one route: put on the route
/// with <see cref="ApiDocExtensions.WithApiDoc"/> where it is mapped, so the document is written
/// from the routes themselves. A route without one is not in the document.
/// </summary>
/// <param name="Tag">The group the route is listed under: <c>Users</c>.</param>
/// <param name="Summary">One line saying what the route answers.</param>
public sealed record ApiDoc(string Tag, string Summary)
{
    /// <summary>More than the summary says: limits, who may call, what a refusal looks like.</summary>
    public string? Description { get; init; }

    /// <summary>The type the route answers as JSON with a 200; null when it has no contract type.</summary>
    public Type? Response { get; init; }

    /// <summary>What a 200 is sent as, when it is not JSON: <c>text/xml</c>.</summary>
    public string? ResponseContentType { get; init; }

    /// <summary>The type the route reads from the request's JSON body; null when it reads none or has no contract type for it.</summary>
    public Type? Body { get; init; }

    /// <summary>What the route reads beside its address: query values and headers. The address's own parameters are read from its pattern.</summary>
    public ImmutableArray<ApiDocParameter> Parameters { get; init; } = [];

    /// <summary>The keys a caller sends to be let in, any one of which is enough; none when the route is open.</summary>
    public ImmutableArray<ApiDocKey> Keys { get; init; } = [];
}
