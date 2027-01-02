using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging;

namespace Turbo.Admin.Api;

/// <summary>A form with one <c>file</c> in it, read whole within a limit.</summary>
internal sealed record AdminFileForm(IFormCollection Form, string FileName, byte[] Data)
{
    /// <summary>Room for the form's other fields and boundaries, beside the file itself.</summary>
    private const long OVERHEAD_BYTES = 64 * 1024;

    /// <summary>The request's form and its file, or the answer that says why there is none.</summary>
    public static async Task<(AdminFileForm? Form, IResult? Refusal)> ReadAsync(
        HttpContext http,
        long maxBytes,
        ILogger logger,
        CancellationToken ct
    )
    {
        if (!http.Request.HasFormContentType)
            return (null, Refused("Send the file as a form."));

        var tooLarge = string.Create(
            CultureInfo.InvariantCulture,
            $"The file is larger than {maxBytes / (1024 * 1024)} MB."
        );

        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
            limit.MaxRequestBodySize = maxBytes + OVERHEAD_BYTES;

        IFormCollection form;

        try
        {
            form = await http.Request.ReadFormAsync(ct).ConfigureAwait(false);
        }
        catch (BadHttpRequestException ex)
            when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return (null, Refused(tooLarge));
        }
        catch (InvalidDataException ex)
        {
            logger.LogWarning(ex, "The form sent to {Path} could not be read", http.Request.Path);

            return (null, Refused($"The form could not be read: {ex.Message}"));
        }

        if (form.Files.GetFile("file") is not { } file)
            return (null, Refused("Choose a file."));

        if (file.Length > maxBytes)
            return (null, Refused(tooLarge));

        using var memory = new MemoryStream((int)file.Length);
        var stream = file.OpenReadStream();
        await using var streamScope = stream.ConfigureAwait(false);

        await stream.CopyToAsync(memory, ct).ConfigureAwait(false);

        return (new AdminFileForm(form, file.FileName, memory.ToArray()), null);
    }

    private static IResult Refused(string why) =>
        AdminResults.Error(StatusCodes.Status400BadRequest, why);
}
