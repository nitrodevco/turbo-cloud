namespace Turbo.Primitives.Crypto;

/// <summary>RSA with the hotel's own key pair, read again whenever the setting that holds it changes.</summary>
public interface IRsaService
{
    /// <summary>The public half of the pair; null while the hotel has none, when nothing else here can be called.</summary>
    public RsaPublicKey? PublicKey { get; }

    public byte[] Encrypt(byte[] data);
    public byte[] Decrypt(byte[] data);
    public byte[] Sign(byte[] data);
    public bool Verify(byte[] data, byte[] signature);
}
