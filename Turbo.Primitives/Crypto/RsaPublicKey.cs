namespace Turbo.Primitives.Crypto;

/// <summary>
/// The public half of the server's RSA key pair, as a client is built with it: both numbers in
/// lower-case hex.
/// </summary>
public sealed record RsaPublicKey(string Modulus, string Exponent);
