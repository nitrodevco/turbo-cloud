using System;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Networking.Capabilities;
using Turbo.Primitives.Networking.Extensions;

namespace Turbo.Players.Grains;

internal sealed partial class PlayerPresenceGrain
{
    public Task SetClientCapabilitiesAsync(
        ImmutableArray<ClientCapabilitySnapshot> capabilities,
        CancellationToken ct
    )
    {
        // Only a session can have asked; one arriving with none attached is dropped.
        if (_sessionObserver is null)
            return Task.CompletedTask;

        _state.ClientCapabilities = capabilities.ToImmutableDictionary(
            x => x.Name,
            x => x.Version,
            StringComparer.Ordinal
        );

        return Task.CompletedTask;
    }

    public Task SetClientBuildAsync(string build, CancellationToken ct)
    {
        // As above: only a session can have named one.
        if (_sessionObserver is not null)
            _state.ClientBuild = build;

        return Task.CompletedTask;
    }

    public Task<string> GetClientBuildAsync(CancellationToken ct) =>
        Task.FromResult(_sessionObserver is null ? string.Empty : _state.ClientBuild);

    public Task<int> GetClientCapabilityVersionAsync(
        SessionKey sessionKey,
        string name,
        CancellationToken ct
    ) =>
        Task.FromResult(
            _sessionObserver is not null
            && _state.SessionKey == sessionKey
            && _state.ClientCapabilities.TryGetValue(name, out var version)
                ? version
                : 0
        );

    /// <summary>
    /// Whether the current session accepted the extension <paramref name="composer"/> belongs to;
    /// a plugin's packet that names none (<see cref="WrittenExtensionPacket"/>) goes to every one.
    /// </summary>
    private bool AcceptsExtension(ICapabilityComposer composer) =>
        composer.Capability.Length == 0
        || _state.ClientCapabilities.ContainsKey(composer.Capability);
}
