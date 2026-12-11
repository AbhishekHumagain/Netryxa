using Static.Domain.Enums;

namespace Static.Application.Common.CurrentUserService;

public interface ICurrentUserService : UserSession.CurrentUser.Guid.ICurrentUserService<StaticRole>
{
}