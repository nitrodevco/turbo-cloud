namespace Turbo.Gamedata.Figures;

/// <summary>What the tables of the hotel's figure data stand at (<see cref="FigureRows.StampAsync"/>).</summary>
internal sealed record FigureStamp(
    RowsStamp Colors,
    RowsStamp SetTypes,
    RowsStamp Sets,
    RowsStamp SetParts
);
