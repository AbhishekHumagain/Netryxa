using Static.Domain.Entities;

namespace Static.Application.Common.Interfaces;

public interface IUserStore
{
    Task<User?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task AddAsync(User user, CancellationToken cancellationToken = default);
    void Update(User user);
}
