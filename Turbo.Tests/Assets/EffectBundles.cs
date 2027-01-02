using System.Text;
using System.Text.Json.Nodes;
using Turbo.Assets.Nitro;

namespace Turbo.Tests.Assets;

/// <summary>
/// Avatar effect libraries as the converter writes them, small: an animation named for the
/// effect's number, with one sprite, and the pictures the sprite is drawn from.
/// </summary>
internal static class EffectBundles
{
    /// <summary>
    /// A library drawn for effect <paramref name="number"/>, carrying its own pictures: one, a
    /// second drawn from it, and another name for it.
    /// </summary>
    public static byte[] Effect(string name, int number) =>
        Bundle(
            name,
            [
                new JsonObject { ["name"] = $"h_std_fx{number}_1_0_0" },
                new JsonObject
                {
                    ["name"] = $"h_std_fx{number}_1_2_0",
                    ["source"] = $"h_std_fx{number}_1_0_0",
                },
            ],
            [
                new JsonObject
                {
                    ["name"] = $"h_std_fx{number}_1_4_0",
                    ["link"] = $"h_std_fx{number}_1_0_0",
                },
            ],
            Animation(number, number),
            [$"{name}_h_std_fx{number}_1_0_0"]
        );

    /// <summary>
    /// A library that is effect <paramref name="number"/> and carries no pictures: its sprite is
    /// drawn from those of <paramref name="from"/>, which another library carries, as Habbo's
    /// blue Freeze shield is drawn from the red one's.
    /// </summary>
    public static byte[] Borrowing(string name, int number, int from) =>
        Bundle(name, [], [], Animation(number, from), []);

    /// <summary>A dance: a library that is no numbered effect.</summary>
    public static byte[] Dance(string name) =>
        Bundle(name, [], [], new JsonObject { ["name"] = "dance.1" }, []);

    private static JsonObject Animation(int number, int from) =>
        new()
        {
            ["name"] = $"fx.{number}",
            ["sprites"] = new JsonArray(
                new JsonObject { ["id"] = "avatar" },
                new JsonObject
                {
                    ["id"] = $"fx{number}_1",
                    ["member"] = $"std_fx{from}_1",
                    ["directions"] = 1,
                }
            ),
            ["adds"] = new JsonArray(
                new JsonObject
                {
                    ["id"] = $"fx{number}_1",
                    ["align"] = "top",
                    ["base"] = "1",
                }
            ),
            ["frames"] = new JsonArray(
                new JsonObject
                {
                    ["fxs"] = new JsonArray(
                        new JsonObject { ["id"] = $"fx{number}_1", ["frame"] = 0 }
                    ),
                }
            ),
        };

    private static byte[] Bundle(
        string name,
        JsonNode[] assets,
        JsonNode[] aliases,
        JsonObject animation,
        string[] frames
    ) =>
        NitroBundle
            .Create(
                new Dictionary<string, byte[]>
                {
                    [$"{name}.json"] = Encoding.UTF8.GetBytes(
                        new JsonObject
                        {
                            ["type"] = "fx",
                            ["assets"] = new JsonArray(assets),
                            ["aliases"] = new JsonArray(aliases),
                            ["animations"] = new JsonArray(animation),
                        }.ToJsonString()
                    ),
                    [$"{name}_spritesheet.json"] = Encoding.UTF8.GetBytes(
                        new JsonObject
                        {
                            ["frames"] = new JsonObject(
                                frames.Select(x => new KeyValuePair<string, JsonNode?>(
                                    x,
                                    new JsonObject()
                                ))
                            ),
                        }.ToJsonString()
                    ),
                }
            )
            .Write();
}
