using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Infrastructure.Data
{
    /// <summary>Read-only projection of the existing workflow status master for citizen queue ordering.</summary>
    internal sealed class ApplicationQueueStatusRow
    {
        public int Id { get; set; }
        public WfStatus Category { get; set; }
    }
}
