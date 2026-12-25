using System.Collections.Generic;
using Turbo.Primitives.Gamedata.Snapshots;

namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// The files clients are sent now (the external variables among them), and the variables that carry
/// each file's address.
/// </summary>
public sealed record GamedataFilesResponse(
    GamedataFileSnapshot FurnitureData,
    GamedataFileSnapshot ExternalTexts,
    GamedataFileSnapshot ProductData,
    GamedataFileSnapshot FigureData,
    GamedataFileSnapshot ExternalVariables,
    GamedataFileSnapshot FigureMap,
    GamedataFileSnapshot EffectMap,
    IReadOnlyDictionary<string, IReadOnlyList<string>> FileKeys
);
