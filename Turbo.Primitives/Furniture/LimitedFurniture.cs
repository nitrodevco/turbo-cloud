using System.Collections.Generic;
using System.Text.Json;
using Turbo.Primitives.Furniture.Enums;

namespace Turbo.Primitives.Furniture;

/// <summary>A limited edition furni: one numbered copy of a series.</summary>
public static class LimitedFurniture
{
    /// <summary>What a copy starts with: its serial and the size of its series travel in its state.</summary>
    public static string ExtraData(int serialNumber, int seriesSize) =>
        JsonSerializer.Serialize(
            new Dictionary<string, object>
            {
                [ExtraDataSectionType.STUFF] = new
                {
                    UniqueNumber = serialNumber,
                    UniqueSeries = seriesSize,
                    Data = "0",
                },
            }
        );
}
