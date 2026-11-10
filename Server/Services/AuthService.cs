using Microsoft.AspNetCore.Http;
using Zepwire.Shared.Entities;

namespace Zepwire.Server.Services;

public interface IAuthService
{
    Task<bool> IsAuthenticated();
    Task<Result<ZepwireUser>> GetUser();
}

public class AuthService : IAuthService
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IDataService _dataService;

    public AuthService(
        IHttpContextAccessor httpContextAccessor,
        IDataService dataService)
    {
        _httpContextAccessor = httpContextAccessor;
        _dataService = dataService;
    }

    public Task<bool> IsAuthenticated()
    {
        var user = _httpContextAccessor.HttpContext?.User;
        return Task.FromResult(user?.Identity?.IsAuthenticated ?? false);
    }

    public async Task<Result<ZepwireUser>> GetUser()
    {
        var user = _httpContextAccessor.HttpContext?.User;

        if (user?.Identity?.IsAuthenticated == true)
        {
            return await _dataService.GetUserByName($"{user.Identity.Name}");
        }

        return Result.Fail<ZepwireUser>("Not authenticated.");
    }
}
