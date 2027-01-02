using System.Text.Json.Nodes;
using Turbo.Database.Entities;
using Turbo.Habbo.Files;
using Turbo.Primitives.Gamedata.Enums;

namespace Turbo.Gamedata.Figures;

/// <summary>One record of the hotel's figure data with the row it is read from (<see cref="FigureRows"/>).</summary>
internal sealed record FigureRow(FigureRecordKind Kind, TurboEntity Entity, JsonObject Record)
{
    /// <summary>A colour's <c>palette/id</c>, a kind's type, a piece's id.</summary>
    public string Key { get; } = FigureRecords.KeyOf(Kind, Record);

    /// <summary>What it is listed under: a colour's palette, a kind's own type, a piece's kind.</summary>
    public string Group { get; } = FigureRecords.GroupOf(Kind, Record);

    /// <summary>Its fields as text, to compare and record.</summary>
    public string Data { get; } = FigureRecords.Json(Record);
}
