using System.Text.Json.Serialization;

namespace ATOGRegistration.DynamicDashboard.Contracts.Response
{
    public class PaginatedResult
    {
        public int TotalCount { get; init; }
        public int Page { get; init; }
        public int PageSize { get; init; }
        public int TotalPages => (int)Math.Ceiling(TotalCount / (double)Math.Max(PageSize, 1));
        public bool HasPreviousPage => Page > 1;
        public bool HasNextPage => Page < TotalPages;
        public bool IsSuccess { get; set; }
        public string? Message { get; set; }
    }

    public sealed class PaginatedResult<T> : PaginatedResult
    {
        public IReadOnlyCollection<T> Items { get; init; } = Array.Empty<T>();

        [JsonConstructor]
        private PaginatedResult()
        {
        }
        public PaginatedResult(IEnumerable<T> items, int totalCount, int page, int pageSize)
        {
            IsSuccess = true;
            Items = items?.ToArray() ?? Array.Empty<T>();
            TotalCount = totalCount;
            Page = page;
            PageSize = pageSize;
        }

        public static PaginatedResult<T> Create(IEnumerable<T> items, int totalCount, int page, int pageSize)
        {
            return new PaginatedResult<T>(items, totalCount, page, pageSize);
        }
        public static PaginatedResult<T> Fail(string message)
        {
            return new PaginatedResult<T>
            {
                IsSuccess = false,
                Message = message,
                Items = Array.Empty<T>()
            };
        }
    }
}