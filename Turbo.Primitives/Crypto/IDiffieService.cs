namespace Turbo.Primitives.Crypto;

public interface IDiffieService
{
    /// <summary>Whether the hotel has a key pair to exchange keys with; without one no exchange can start.</summary>
    public bool HasKey { get; }

    public byte[] GenerateSharedKey(string publicKey);

    //public BigInteger DecryptBigInteger(string str);
    public string GetSignedPrime();
    public string GetSignedGenerator();

    //public string EncryptBigInteger(BigInteger integer);
    public byte[] GetSharedKey(string publicKeyStr);
    public string GetPublicKey();
}
