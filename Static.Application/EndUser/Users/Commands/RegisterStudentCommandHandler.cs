using Static.Domain.Entities;
using Static.Application.Common.Interfaces;
using Static.Domain.Enums;
using Static.Application.Common.Identity;
using Static.MediatR.Command;
using Static.Results;

namespace Static.Application.EndUser.Users.Commands;

internal sealed class RegisterStudentCommandHandler(
    IKeycloakAdminService adminService,
    IUserStore userRepo)
    : ICommandHandler<RegisterStudentCommand, string>
{
    private const string StudentRole = "Student";

    public async Task<Result<string>> Handle(RegisterStudentCommand request, CancellationToken cancellationToken)
    {
        try
        {
            var userId = await adminService.CreateUserAsync(
                request.Username,
                request.Email,
                request.FirstName,
                request.LastName,
                request.Password,
                StudentRole,
                cancellationToken);

            // Mirror the Keycloak user into the local store so it can be referenced
            // by content audit fields and surfaced in admin dashboards. The local Id
            // matches the Keycloak user id (the token 'sub' used as OwnerId/CreatorUserId).
            await userRepo.AddAsync(new User
            {
                Id           = Guid.Parse(userId),
                FullName     = $"{request.FirstName} {request.LastName}".Trim(),
                EmailAddress = request.Email,
                Role         = StaticRole.Student
            }, cancellationToken);

            return Result<string>.From(userId);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("already exists"))
        {
            return UserErrors.AlreadyExists(request.Username);
        }
        catch (HttpRequestException)
        {
            return UserErrors.IdentityProviderUnavailable;
        }
    }
}
