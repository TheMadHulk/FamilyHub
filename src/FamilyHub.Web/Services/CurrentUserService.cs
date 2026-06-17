using System.Security.Claims;
using FamilyHub.Application.Interfaces;

namespace FamilyHub.Web.Services;

public interface ICurrentUserService
{
    bool IsAuthenticated { get; }
    string? Email { get; }
    string? DisplayName { get; }
    Task<Guid?> GetUserIdAsync();
}

public class CurrentUserService(IHttpContextAccessor httpContextAccessor, IUserService userService) : ICurrentUserService
{
    private readonly ClaimsPrincipal? _user = httpContextAccessor.HttpContext?.User;

    public bool IsAuthenticated => _user?.Identity?.IsAuthenticated == true;
    public string? Email => _user?.FindFirst(ClaimTypes.Email)?.Value;
    public string? DisplayName => _user?.FindFirst(ClaimTypes.Name)?.Value ?? Email;

    public async Task<Guid?> GetUserIdAsync()
    {
        if (Email is null) return null;
        return await userService.GetUserIdByEmailAsync(Email);
    }
}
