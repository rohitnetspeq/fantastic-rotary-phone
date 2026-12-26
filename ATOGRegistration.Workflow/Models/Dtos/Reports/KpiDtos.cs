namespace ATOGRegistration.Workflow.Models.Dtos.Reports
{
    public class WorkflowKpiQuery
    {
        public string? ServiceCode { get; set; }
        public long? DistrictID { get; set; }
        public long? BlockID { get; set; }

        /// <summary>Applications started on or after this date (UTC). Open tasks are always current.</summary>
        public DateTime? From { get; set; }

        /// <summary>Applications started before the end of this date (UTC).</summary>
        public DateTime? To { get; set; }
    }

    /// <summary>
    /// Workflow figures shaped for dashboard widgets: metrics under "summary", lists of { label, count }
    /// for progress lists and charts.
    /// </summary>
    public class WorkflowKpiDto
    {
        public WorkflowKpiSummary Summary { get; set; } = new();
        public List<KpiCount> ByStatus { get; set; } = new();
        public List<KpiStep> ByStep { get; set; } = new();
        public List<KpiOfficer> ByOfficer { get; set; } = new();
        public List<KpiDay> Trend { get; set; } = new();
    }

    public class WorkflowKpiSummary
    {
        /// <summary>Applications on a workflow (started in the period).</summary>
        public int Total { get; set; }
        public int InProgress { get; set; }
        public int UnderReview { get; set; }
        public int WithApplicant { get; set; }
        public int PaymentPending { get; set; }
        public int GenerationPending { get; set; }
        public int Approved { get; set; }
        public int Rejected { get; set; }
        public int Finished { get; set; }

        /// <summary>Officer tasks waiting now, and how many of them are past their due date.</summary>
        public int OpenTasks { get; set; }
        public int OverdueTasks { get; set; }
        public int UnassignedTasks { get; set; }

        /// <summary>Average days from submission to finish, for applications finished in the period.</summary>
        public double? AverageDaysToFinish { get; set; }
    }

    public class KpiCount
    {
        public string Key { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public int Count { get; set; }
    }

    public class KpiStep
    {
        public string Label { get; set; } = string.Empty;
        public int Count { get; set; }
        public int Overdue { get; set; }
        public double AverageWaitHours { get; set; }
    }

    public class KpiOfficer
    {
        public string UserId { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public int Count { get; set; }
        public int Overdue { get; set; }
    }

    public class KpiDay
    {
        /// <summary>yyyy-MM-dd</summary>
        public string Label { get; set; } = string.Empty;
        public int Started { get; set; }
        public int Finished { get; set; }
    }
}
