using StoreManager.Application.Interfaces;

namespace StoreManager.Infrastructure.Security;

/// <summary>BCrypt password hashing (adaptive, salted, slow by design).</summary>
public class PasswordHasher : IPasswordHasher
{
    public string Hash(string password) => BCrypt.Net.BCrypt.HashPassword(password);

    public bool Verify(string password, string hash)
    {
        try
        {
            return BCrypt.Net.BCrypt.Verify(password, hash);
        }
        catch (BCrypt.Net.SaltParseException)
        {
            return false;
        }
    }
}
