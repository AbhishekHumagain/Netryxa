using Microsoft.EntityFrameworkCore;
using Static.QueryUtils.Pagination;
using Static.QueryUtils.Pagination.Extensions;
using Static.QueryUtils.Pagination.Filter;

namespace Static.EntityFrameworkCore.Extensions;

public static class PaginationExtensions
{
    public static async Task<PaginatedList<T>> ToPaginatedListAsync<T>(this IQueryable<T> source,
        IPaginationFilter filter, CancellationToken cancellationToken = default) where T : class
        => await source.ToPaginatedListAsync(filter, await source.CountAsync(cancellationToken), cancellationToken);

    public static async Task<PaginatedList<T>> ToPaginatedListAsync<T>(this IQueryable<T> source,
        IPaginationFilter filter, int totalItems, CancellationToken cancellationToken = default) where T : class
    {
        var items = await filter.ApplyPagingIfEnabled(source.AsNoTracking()).ToArrayAsync(cancellationToken);
        return PaginatedList<T>.Create(items, filter, totalItems);
    }
}
