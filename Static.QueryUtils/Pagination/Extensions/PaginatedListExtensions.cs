using Static.QueryUtils.Pagination.Filter;

namespace Static.QueryUtils.Pagination.Extensions;

public static class PaginatedListExtensions
{
    public static PaginatedList<TDestination> ToPaginatedList<TDestination>(this IEnumerable<TDestination> enumerable, IPaginationFilter paginationFilter) 
        where TDestination : class
        => PaginatedList<TDestination>.Create(enumerable, paginationFilter);
    
    public static PaginatedList<TDestination> ToPaginatedList<TDestination>(this IEnumerable<TDestination> enumerable, IPaginationFilter paginationFilter, int totalItems) 
        where TDestination : class
        => PaginatedList<TDestination>.Create(enumerable, paginationFilter, totalItems);
}