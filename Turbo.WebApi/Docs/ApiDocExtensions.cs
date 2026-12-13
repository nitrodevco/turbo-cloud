using Microsoft.AspNetCore.Builder;

namespace Turbo.WebApi.Docs;

public static class ApiDocExtensions
{
    /// <summary>Puts the route in the hotel's API document, described by <paramref name="doc"/>.</summary>
    public static TBuilder WithApiDoc<TBuilder>(this TBuilder builder, ApiDoc doc)
        where TBuilder : IEndpointConventionBuilder => builder.WithMetadata(doc);
}
