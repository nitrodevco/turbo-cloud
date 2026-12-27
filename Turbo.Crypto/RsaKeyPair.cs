using System;
using System.Security.Cryptography;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Security;
using Turbo.Primitives.Crypto;

namespace Turbo.Crypto;

/// <summary>An RSA key pair as the hotel keeps it (<see cref="Text"/>) and as it is used.</summary>
internal sealed class RsaKeyPair
{
    private const int KEY_BITS = 2048;

    private RsaKeyPair(string text, RsaPrivateCrtKeyParameters key)
    {
        Text = text;
        Private = key;
        Public = new RsaKeyParameters(false, key.Modulus, key.PublicExponent);
        ClientKey = new RsaPublicKey(key.Modulus.ToString(16), key.PublicExponent.ToString(16));
    }

    /// <summary>The private key in PKCS#8, as base64; it holds the public half too.</summary>
    public string Text { get; }

    public RsaKeyParameters Private { get; }

    public RsaKeyParameters Public { get; }

    public RsaPublicKey ClientKey { get; }

    /// <summary>A new pair, as <see cref="Text"/> has it.</summary>
    public static string Create()
    {
        using var rsa = RSA.Create(KEY_BITS);

        return Convert.ToBase64String(rsa.ExportPkcs8PrivateKey());
    }

    /// <summary>Reads a pair; throws <see cref="InvalidOperationException"/> naming <paramref name="setting"/> when it is none.</summary>
    public static RsaKeyPair Read(string text, string setting)
    {
        try
        {
            if (
                PrivateKeyFactory.CreateKey(Convert.FromBase64String(text))
                is RsaPrivateCrtKeyParameters key
            )
                return new RsaKeyPair(text, key);
        }
        catch (Exception ex)
        {
            // The parser's own exceptions are of many kinds, and none says which setting it read.
            throw new InvalidOperationException(NotAPair(setting), ex);
        }

        throw new InvalidOperationException(NotAPair(setting));
    }

    private static string NotAPair(string setting) =>
        $"{setting} is not an RSA private key (PKCS#8 as base64). Put the setting back to have the server make a new one.";
}
