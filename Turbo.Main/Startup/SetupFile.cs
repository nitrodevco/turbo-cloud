using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace Turbo.Main.Startup;

/// <summary>Reads the files <c>Turbo.Main setup</c> is given, which are JSON.</summary>
internal static class SetupFile
{
    private static readonly JsonSerializerOptions READING = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    /// <exception cref="ArgumentException">There is no such file, or it can't be read as one.</exception>
    public static async Task<T> ReadAsync<T>(string path, CancellationToken ct)
    {
        try
        {
            var json = await File.ReadAllTextAsync(path, ct).ConfigureAwait(false);

            return JsonSerializer.Deserialize<T>(json, READING)
                ?? throw new ArgumentException($"{path} is empty.");
        }
        catch (Exception ex)
            when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            throw new ArgumentException($"{path} can't be read: {ex.Message}", ex);
        }
    }
}
