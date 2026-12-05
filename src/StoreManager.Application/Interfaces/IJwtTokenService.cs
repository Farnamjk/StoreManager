using StoreManager.Domain.Entities;

namespace StoreManager.Application.Interfaces;

public interface IJwtTokenService
{
    string CreateToken(User user);
    DateTime GetAccessTokenExpiry();
}
