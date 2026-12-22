using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;

namespace ATOGRegistration.DynamicDashboard.Reporting;

internal static class QueryableExecutionExtensions
{
    public static Task<List<T>> ToListSmartAsync<T>(
        this IQueryable<T> source,
        CancellationToken cancellationToken = default)
    {
        if (source.Provider is IAsyncQueryProvider)
            return source.ToListAsync(cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(source.ToList());
    }

    public static Task<int> CountSmartAsync<T>(
        this IQueryable<T> source,
        CancellationToken cancellationToken = default)
    {
        if (source.Provider is IAsyncQueryProvider)
            return source.CountAsync(cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(source.Count());
    }
}