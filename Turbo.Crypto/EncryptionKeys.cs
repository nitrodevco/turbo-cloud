using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Crypto.Configuration;
using Turbo.Primitives.Crypto;
using Turbo.Primitives.Players;
using Turbo.Primitives.Settings;

namespace Turbo.Crypto;

/// <summary>
/// Gives client builds the hotel's public key, making the pair the first time one is needed and
/// saving it as <see cref="CryptoConfig.KeyPair"/>.
/// </summary>
internal sealed class EncryptionKeys(
    IRsaService rsaService,
    IOptionsMonitor<CryptoConfig> config,
    IServerSettings settings,
    ILogger<IEncryptionKeys> logger
) : IEncryptionKeys
{
    /// <summary>Whom the saved pair is recorded as set by: no player.</summary>
    private static readonly PlayerId NOBODY = new(0);

    private readonly IRsaService _rsaService = rsaService;
    private readonly IOptionsMonitor<CryptoConfig> _config = config;
    private readonly IServerSettings _settings = settings;
    private readonly ILogger<IEncryptionKeys> _logger = logger;

    // Two builds asking at once are given the same pair.
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<RsaPublicKey?> GetClientKeyAsync(CancellationToken ct)
    {
        if (!_config.CurrentValue.Enabled)
            return null;

        if (_rsaService.PublicKey is { } key)
            return key;

        await _gate.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            if (_rsaService.PublicKey is { } made)
                return made;

            // The hotel may have a pair among the settings that were not read, and a new one
            // over it would shut out every client built with it.
            if (_settings.StartupLoadError is { } error)
                throw new InvalidOperationException(
                    $"The hotel's encryption key can't be read, as the server started without the panel's settings: {error}"
                );

            await _settings
                .SaveAsync(
                    CryptoConfig.KEY_PAIR_PATH,
                    JsonSerializer.Serialize(RsaKeyPair.Create()),
                    NOBODY,
                    ct
                )
                .ConfigureAwait(false);

            _logger.LogInformation(
                "Made the hotel's encryption key pair and saved it as {Path}",
                CryptoConfig.KEY_PAIR_PATH
            );

            return _rsaService.PublicKey
                ?? throw new InvalidOperationException(
                    $"{CryptoConfig.KEY_PAIR_PATH} was saved, but the server does not read it."
                );
        }
        finally
        {
            _gate.Release();
        }
    }
}
