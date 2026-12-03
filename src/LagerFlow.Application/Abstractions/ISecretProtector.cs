namespace LagerFlow.Application.Abstractions;

/// <summary>Reversible encryption for secrets we have to read back later (TOTP keys).</summary>
public interface ISecretProtector
{
    string Protect(string plaintext);
    string Unprotect(string protectedValue);
}
