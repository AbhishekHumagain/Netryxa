using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Static.Domain.Enums;

namespace Static.Application.Common.CurrentUserService;

public class CurrentUserService(
    IHttpContextAccessor httpContextAccessor
) : UserSession.CurrentUser.Guid.CurrentUserService<StaticRole>(httpContextAccessor), ICurrentUserService
{
    
}

public static class CurrentUserServiceExtensions
{
    public static IServiceCollection AddCurrentUserService(this IServiceCollection services) =>
        services.AddScoped<ICurrentUserService, CurrentUserService>();
}