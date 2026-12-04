namespace Construction.Core.Core.Application.Ports;

/// <summary>
/// Protects values that must never be stored in clear text. Implementations must use a real
/// keyed protection mechanism; the port exists so the domain and application layers never
/// depend on a specific cryptography library.
/// </summary>
public interface ISecretProtector
{
    /// <summary>Encrypts <paramref name="plaintext"/> and returns an opaque, storable string.</summary>
    string Protect(string plaintext);

    /// <summary>Reverses <see cref="Protect"/>. Throws if the payload cannot be authenticated.</summary>
    string Unprotect(string protectedValue);

    /// <summary>
    /// Deterministic, non-reversible fingerprint used for equality and duplicate detection.
    /// Two identical inputs must always produce the same value; the output must not allow recovery.
    /// </summary>
    string Fingerprint(string plaintext);
}
