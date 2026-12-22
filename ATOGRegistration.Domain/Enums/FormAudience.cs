namespace ATOGRegistration.Domain.Enums
{
    /// <summary>Who fills a form.</summary>
    public enum FormAudience
    {
        /// <summary>An application form applicants submit (listed and opened for them when published).</summary>
        Applicant = 0,

        /// <summary>
        /// A report officers fill at a workflow step (e.g. inspection report). Never listed, opened or submitted as an
        /// application, whatever its status; only the mapped roles fill it, and only officers see the saved reports.
        /// </summary>
        OfficerReport = 1
    }
}
