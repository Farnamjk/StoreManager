using StoreManager.Web.Models;

namespace StoreManager.Web.Services;

/// <summary>Per-circuit login state (Blazor Server keeps one circuit per browser tab).</summary>
public sealed class AuthState
{
    public string? Token { get; private set; }
    public string? RefreshToken { get; private set; }
    public string? Email { get; private set; }
    public string? Role { get; private set; }

    public bool IsLoggedIn => Token is not null;

    /// <summary>True when signed in automatically as the demo customer for browsing.</summary>
    public bool IsDemoCustomer { get; private set; }

    public event Action? Changed;

    public void Set(AuthResponse auth, bool isDemo = false)
    {
        Token = auth.Token;
        RefreshToken = auth.RefreshToken;
        Email = auth.Email;
        Role = auth.Role;
        IsDemoCustomer = isDemo;
        Changed?.Invoke();
    }

    public void Clear()
    {
        Token = null;
        RefreshToken = null;
        Email = null;
        Role = null;
        IsDemoCustomer = false;
        Changed?.Invoke();
    }
}
