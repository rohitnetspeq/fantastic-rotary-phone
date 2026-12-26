using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.Application.DTOs
{
    /// <summary>Unsaved answers of a form being filled in (see utblFormAutosave).</summary>
    public class FormAutosaveDto
    {
        public string Scope { get; set; } = string.Empty;
        public string DataJson { get; set; } = "{}";
        public DateTime SavedOn { get; set; }
    }

    public class SaveFormAutosaveDto
    {
        /// <summary>e.g. form:{formId}:new, app:{applicationId}, task:{taskId}:{formId}.</summary>
        [Required, StringLength(200), RegularExpression(FormAutosaveScope.Pattern, ErrorMessage = "The draft key is not valid.")]
        public string Scope { get; set; } = string.Empty;

        [Required]
        public string DataJson { get; set; } = "{}";
    }

    public class DiscardFormAutosaveDto
    {
        [Required, StringLength(200), RegularExpression(FormAutosaveScope.Pattern, ErrorMessage = "The draft key is not valid.")]
        public string Scope { get; set; } = string.Empty;
    }

    public static class FormAutosaveScope
    {
        public const string Pattern = "^[A-Za-z0-9:_.-]{1,200}$";

        /// <summary>Largest draft kept (files are uploaded as they are chosen, so answers hold only their addresses).</summary>
        public const int MaxChars = 2_000_000;
    }
}
