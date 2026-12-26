namespace ATOGRegistration.Application.DTOs.Dashboard
{
    public class ApplicationFilter
    {
        public int PageNo { get; set; } = 1;
        public int PageSize { get; set; } = 10;
        public string? SearchTerm { get; set; }
        public string? Status { get; set; }
        public long? Survey { get; set; }
        public long? District { get; set; }
        public long? Block { get; set; }
        public long? GPU { get; set; }
        public string? Form { get; set; }
        public string? Gender { get; set; }
        public long? Disability { get; set; }

        /* Implicit filters */
        public bool? HasCaregiver { get; set; }
        public bool? HasPaidCaregiver { get; set; }
        public bool? HasPension { get; set; }
        public bool? IsReceivingService { get; set; }

        public bool? IsDead { get; set; }
        public bool? IsDeceased { get; set; }

        /* Sorting */
        public string? SortBy { get; set; }
        public string? SortDirection { get; set; }

        /* Report export specs */
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public string? FileName { get; set; } = "Applications";
        public string? FileType { get; set; }
    }
}
