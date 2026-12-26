namespace ATOGRegistration.Application.DTOs
{
    public class FilterQuery
    {
        public int PageNo { get; set; } = 1;
        public int PageSize { get; set; } = 10;
        public string? SearchTerm { get; set; } = default!;
    }
}
