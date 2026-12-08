using System.Text.Json.Serialization;

namespace ATOGRegistration.Shared.Models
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
    //public sealed class PaginatedResult<T> : PaginatedResult
    //{
    //    public IReadOnlyCollection<T> Items { get; init; } = Array.Empty<T>();

    //    public static PaginatedResult<T> Create(IEnumerable<T> items, int totalCount, int page, int pageSize)
    //    {
    //        return new PaginatedResult<T>
    //        {
    //            IsSuccess = true,
    //            Items = items.ToArray(),
    //            TotalCount = totalCount,
    //            Page = page,
    //            PageSize = pageSize
    //        };
    //    }
    //    public static PaginatedResult<T> Fail(string message)
    //    {
    //        return new PaginatedResult<T>
    //        {
    //            IsSuccess = false,
    //            Message = message
    //        };
    //    }
    //}

    public class PagedRequest
    {
        public int PageNumber { get; set; } = 1;
        public int Page => PageNumber; // Alias for compatibility
        public int PageSize { get; set; } = 20;
        public string SearchTerm { get; set; } = string.Empty;
        public string SortBy { get; set; } = string.Empty;
        public bool SortDescending { get; set; } = false;
        public string? Status { get; set; } // For filtering by status
    }

    /// This Below Paging are used in Dynamic Form Because JSON deserialization
    public class FormPaginatedResult<T>
    {
        public IEnumerable<T> Items { get; set; } = new List<T>();
        public int TotalCount { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
        public int TotalPages => (int)Math.Ceiling(TotalCount / (double)PageSize);
        public bool HasPreviousPage => Page > 1;
        public bool HasNextPage => Page < TotalPages;

        public FormPaginatedResult()
        {
        }

        public FormPaginatedResult(IEnumerable<T> items, int totalCount, int page, int pageSize)
        {
            Items = items;
            TotalCount = totalCount;
            Page = page;
            PageSize = pageSize;
        }
    }

    public class FormPagedRequest
    {
        public int PageNumber { get; set; } = 1;
        public int Page => PageNumber; // Alias for compatibility
        public int PageSize { get; set; } = 10;
        public string SearchTerm { get; set; } = string.Empty;
        public string SortBy { get; set; } = string.Empty;
        public bool SortDescending { get; set; } = false;
        public string? Status { get; set; } // For filtering by status
    }
}
