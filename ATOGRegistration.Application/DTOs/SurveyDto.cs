using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.Application.DTOs
{
    public class SurveyListItemDto
    {
        public long Id { get; set; }
        public string Name { get; set; } = default!;
        public string Period { get; set; } = default!;
        public bool Status { get; set; }
    }

    public class SurveyDto
    {
        public long? Id { get; set; }
        [Required]
        public string Name { get; set; } = default!;
        [Required]
        public string Period { get; set; } = default!;
        public bool Status { get; set; }
    }

    public class SurveyStatusDto
    {
        public long Id;
        public bool Status;
    }
}
