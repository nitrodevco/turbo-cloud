using System;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Turbo.Admin.Grains;

/// <summary>The secrets the panel hands out (a session, a setup link, a ceremony) and what is kept of them.</summary>
internal static class AdminTokens
{
    private const int TOKEN_BYTES = 32;

    public static string New() =>
        Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TOKEN_BYTES));

    /// <summary>SHA-256 of a token, upper-case hex: all that is ever stored.</summary>
    public static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
