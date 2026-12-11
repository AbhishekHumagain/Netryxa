using Microsoft.EntityFrameworkCore;
using Static.Application.Common.Interfaces;
using Static.Domain.Entities;

namespace Static.Infrastructure.Persistence;

public sealed class UserStore(StaticDbContext context) : IUserStore
{
    public Task<User?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => context.User.SingleOrDefaultAsync(user => user.Id == id, cancellationToken);

    public async Task AddAsync(User user, CancellationToken cancellationToken = default)
        => await context.User.AddAsync(user, cancellationToken);

    public void Update(User user) => context.User.Update(user);
}
