namespace Turbo.WebApi.Docs;

/// <summary>A query value or header a documented route reads (<see cref="ApiDoc.Parameters"/>).</summary>
public sealed record ApiDocParameter(
    string Name,
    ApiDocParameterIn In,
    string Description,
    bool Required = false
);
