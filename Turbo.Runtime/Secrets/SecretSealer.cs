using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Extensions.Logging;

namespace Turbo.Runtime.Secrets;

/// <summary>
/// Seals the secrets a feature has to keep (a publish target's password, a linked repository's
/// token) with AES-GCM, laid out as nonce, tag and ciphertext, so the database or file that holds
/// them does not give them away alone. Each feature has its own sealer, which names its key
/// (<see cref="SecretKeySource"/>) and what it seals.
/// </summary>
/// <param name="unreadable">What staff are told when a saved secret does not unseal.</param>
/// <param name="secret">What is sealed, for the log: "A publish target's saved password".</param>
/// <param name="key">Where the key comes from; asked once, when the first secret is sealed or read.</param>
public abstract class SecretSealer(
    string unreadable,
    string secret,
    Func<SecretKeySource> key,
    ILogger logger
)
{
    private const int KEY_BYTES = 32;
    private const int NONCE_BYTES = 12;
    private const int TAG_BYTES = 16;

    private readonly Lazy<byte[]> _key = new(
        () => LoadKey(key(), logger),
        LazyThreadSafetyMode.ExecutionAndPublication
    );

    public byte[] Seal(string plainText)
    {
        var plain = Encoding.UTF8.GetBytes(plainText);
        var sealedBytes = new byte[NONCE_BYTES + TAG_BYTES + plain.Length];
        var nonce = sealedBytes.AsSpan(0, NONCE_BYTES);
        var tag = sealedBytes.AsSpan(NONCE_BYTES, TAG_BYTES);
        var cipher = sealedBytes.AsSpan(NONCE_BYTES + TAG_BYTES);

        RandomNumberGenerator.Fill(nonce);

        using var aes = new AesGcm(_key.Value, TAG_BYTES);

        aes.Encrypt(nonce, plain, cipher, tag);

        return sealedBytes;
    }

    /// <summary><see cref="Seal"/> as base64, for a secret kept in a text file.</summary>
    public string SealText(string plainText) => Convert.ToBase64String(Seal(plainText));

    /// <summary>
    /// The secret; throws <see cref="InvalidOperationException"/> with the sealer's "unreadable"
    /// message when it was sealed with another key, or is not a sealed secret at all.
    /// </summary>
    public string Unseal(byte[] sealedBytes)
    {
        if (sealedBytes.Length < NONCE_BYTES + TAG_BYTES)
            throw new InvalidOperationException(unreadable);

        var nonce = sealedBytes.AsSpan(0, NONCE_BYTES);
        var tag = sealedBytes.AsSpan(NONCE_BYTES, TAG_BYTES);
        var cipher = sealedBytes.AsSpan(NONCE_BYTES + TAG_BYTES);
        var plain = new byte[cipher.Length];

        try
        {
            using var aes = new AesGcm(_key.Value, TAG_BYTES);

            aes.Decrypt(nonce, cipher, tag, plain);
        }
        catch (CryptographicException ex)
        {
            logger.LogWarning(ex, "{Secret} did not unseal with the key", secret);

            throw new InvalidOperationException(unreadable, ex);
        }

        return Encoding.UTF8.GetString(plain);
    }

    /// <summary><see cref="Unseal"/> of what <see cref="SealText"/> made.</summary>
    public string UnsealText(string sealedText)
    {
        byte[] sealedBytes;

        try
        {
            sealedBytes = Convert.FromBase64String(sealedText);
        }
        catch (FormatException ex)
        {
            logger.LogWarning(ex, "{Secret} is not a sealed secret", secret);

            throw new InvalidOperationException(unreadable, ex);
        }

        return Unseal(sealedBytes);
    }

    private static byte[] LoadKey(SecretKeySource source, ILogger logger)
    {
        if (!string.IsNullOrWhiteSpace(source.Configured))
            return Decode(source.Configured, source.Setting);

        var path = Path.Combine(source.Folder, source.FileName);

        if (File.Exists(path))
            return Decode(File.ReadAllText(path), path);

        Directory.CreateDirectory(source.Folder);

        var key = RandomNumberGenerator.GetBytes(KEY_BYTES);
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
        };

        if (!OperatingSystem.IsWindows())
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

        try
        {
            using var writer = new StreamWriter(path, Encoding.ASCII, options);

            writer.Write(Convert.ToBase64String(key));
        }
        catch (IOException ex) when (File.Exists(path))
        {
            // Another server sharing the folder made it first: theirs is the key.
            logger.LogInformation(ex, "The key {Path} was made elsewhere; using it", path);

            return Decode(File.ReadAllText(path), path);
        }

        logger.LogInformation("Made the key {Path} for sealing secrets", path);

        return key;
    }

    private static byte[] Decode(string base64, string where)
    {
        byte[] key;

        try
        {
            key = Convert.FromBase64String(base64.Trim());
        }
        catch (FormatException ex)
        {
            throw new InvalidOperationException($"{where} is not base64.", ex);
        }

        return key.Length == KEY_BYTES
            ? key
            : throw new InvalidOperationException(
                $"{where} must be {KEY_BYTES} bytes as base64, not {key.Length}."
            );
    }
}
