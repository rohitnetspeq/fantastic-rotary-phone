using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.Application.DTOs
{
    /// <summary>A document rule of an application type (see utblFormDocumentRule).</summary>
    public class FormDocumentRuleDto
    {
        public int? Id { get; set; }

        [Required(ErrorMessage = "Choose the application type."), StringLength(50)]
        public string ServiceCode { get; set; } = string.Empty;

        /// <summary>document | items</summary>
        public string Kind { get; set; } = "document";

        [StringLength(50)]
        public string? DocumentCode { get; set; }

        [StringLength(200)]
        public string? DocumentName { get; set; }

        [StringLength(500)]
        public string? Description { get; set; }

        /// <summary>A prescribed format to download: a stored file's path or an https link, and the link's text.</summary>
        [StringLength(500)]
        public string? TemplatePath { get; set; }

        [StringLength(200)]
        public string? TemplateName { get; set; }

        public bool Required { get; set; } = true;

        [StringLength(1000)]
        public string? Condition { get; set; }

        [StringLength(100)]
        public string? ItemsQuestion { get; set; }

        [StringLength(100)]
        public string? ItemsList { get; set; }

        [StringLength(100)]
        public string? ItemsAttribute { get; set; }

        public int SortOrder { get; set; }
        public bool IsActive { get; set; } = true;
    }

    /// <summary>What the form of an application type gets: its upload questions and calculated values (a preview).</summary>
    public class FormDocumentPreviewDto
    {
        public string QuestionsJson { get; set; } = "[]";
        public string CalculatedValuesJson { get; set; } = "[]";
    }
}
