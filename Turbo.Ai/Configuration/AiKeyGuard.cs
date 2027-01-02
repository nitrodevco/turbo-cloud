using System;
using System.Linq;
using Turbo.Ai.Drivers;
using Turbo.Primitives.Settings;

namespace Turbo.Ai.Configuration;

/// <summary>
/// Keeps a provider's saved key with the address it was entered for. The key is never shown, but
/// whoever may change the providers could have it sent to a server of their own, so a provider
/// that has one is pointed elsewhere only once the key is removed. Its driver's own service is
/// always allowed. <see cref="AiProviderConfig.NoKey"/> is no way around it: it is a switch, and
/// turned off again the key would go out.
/// </summary>
internal sealed class AiKeyGuard : ISettingsChangeGuard
{
    public Type ConfigType => typeof(AiConfig);

    public string? Refuse(object before, object after)
    {
        var (was, now) = ((AiConfig)before, (AiConfig)after);

        foreach (var (name, provider) in now.Providers)
        {
            var key = AiProviders.Key(now, name);

            // A key given in this change was given for this address.
            if (string.IsNullOrWhiteSpace(key) || key != AiProviders.Key(was, name))
                continue;

            var origin = OriginOf(provider.Url, provider.Driver);
            var previous = was
                .Providers.FirstOrDefault(x =>
                    string.Equals(x.Key, name, StringComparison.OrdinalIgnoreCase)
                )
                .Value;

            if (
                origin == OriginOf(string.Empty, provider.Driver)
                || previous is not null && origin == OriginOf(previous.Url, previous.Driver)
            )
                continue;

            return $"{name} has a key, which would be sent to {origin}. Remove its key first, then change the address and enter the key again.";
        }

        return null;
    }

    /// <summary>The server an address is on, its driver's own service for an empty one.</summary>
    private static string OriginOf(string url, string driver)
    {
        if (string.IsNullOrWhiteSpace(url))
            url = driver.ToLowerInvariant() switch
            {
                AnthropicDriver.NAME => AnthropicDriver.DEFAULT_URL,
                OpenAiCompatibleDriver.NAME => OpenAiCompatibleDriver.DEFAULT_URL,
                _ => string.Empty,
            };

        return Uri.TryCreate(url, UriKind.Absolute, out var uri)
            ? uri.GetLeftPart(UriPartial.Authority)
            : url;
    }
}
