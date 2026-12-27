using System;
using System.IO;
using System.Threading;
using Microsoft.Extensions.Options;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Digests;
using Org.BouncyCastle.Crypto.Encodings;
using Org.BouncyCastle.Crypto.Engines;
using Org.BouncyCastle.Crypto.Signers;
using Turbo.Crypto.Configuration;
using Turbo.Primitives.Crypto;

namespace Turbo.Crypto;

public sealed class RsaService(IOptionsMonitor<CryptoConfig> config) : IRsaService
{
    private readonly IOptionsMonitor<CryptoConfig> _config = config;
    private RsaKeyPair? _pair;

    public RsaPublicKey? PublicKey => Pair()?.ClientKey;

    public byte[] Encrypt(byte[] data)
    {
        var cipher = new Pkcs1Encoding(new RsaEngine());

        cipher.Init(true, RequiredPair().Public);

        return cipher.ProcessBlock(data, 0, data.Length);
    }

    public byte[] Decrypt(byte[] data)
    {
        var cipher = new Pkcs1Encoding(new RsaEngine());

        cipher.Init(false, RequiredPair().Private);

        return cipher.ProcessBlock(data, 0, data.Length);
    }

    public byte[] Sign(byte[] data)
    {
        var cipher = new Pkcs1Encoding(new RsaEngine());

        cipher.Init(true, RequiredPair().Private);

        return ProcessData(cipher, data);
    }

    public bool Verify(byte[] data, byte[] signature)
    {
        var verifier = new PssSigner(new RsaEngine(), new Sha256Digest(), 20);

        verifier.Init(false, RequiredPair().Public);
        verifier.BlockUpdate(data, 0, data.Length);

        return verifier.VerifySignature(signature);
    }

    private RsaKeyPair RequiredPair() =>
        Pair() ?? throw new InvalidOperationException($"{CryptoConfig.KEY_PAIR_PATH} is not set.");

    // Read once for each value of the setting, which changes when the server makes its pair.
    private RsaKeyPair? Pair()
    {
        var text = _config.CurrentValue.KeyPair;

        if (text.Length == 0)
            return null;

        var pair = Volatile.Read(ref _pair);

        if (pair?.Text != text)
        {
            pair = RsaKeyPair.Read(text, CryptoConfig.KEY_PAIR_PATH);
            Volatile.Write(ref _pair, pair);
        }

        return pair;
    }

    private static byte[] ProcessData(IAsymmetricBlockCipher cipher, byte[] data)
    {
        var outputStream = new MemoryStream();
        var chunkSize = cipher.GetInputBlockSize();

        for (var chunkPosition = 0; chunkPosition < data.Length; chunkPosition += chunkSize)
        {
            var chunkLength = Math.Min(chunkSize, data.Length - chunkPosition);
            var chunkResult = cipher.ProcessBlock(data, chunkPosition, chunkLength);

            outputStream.Write(chunkResult, 0, chunkResult.Length);
        }

        return outputStream.ToArray();
    }
}
