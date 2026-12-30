using ATOGRegistration.Licensing.Models.Enums;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ATOGRegistration.Licensing.Models.Dtos
{
    /// <summary>A value carried from one licence version to the next (e.g. the renewal amount and its revisions).</summary>
    public class CarriedValue
    {
        /// <summary>Its name: licence.values.&lt;key&gt; in templates and formulas.</summary>
        public string Key { get; set; } = string.Empty;

        /// <summary>Where a version takes it from: data.&lt;question&gt; or reports.&lt;form&gt;.&lt;question&gt; (default data.&lt;key&gt;); unanswered: kept.</summary>
        public string? From { get; set; }
        public string? Label { get; set; }
    }

    /// <summary>A type of change request (e.g. change of name) and the questions it opens.</summary>
    public class AmendmentType
    {
        /// <summary>The answer of the type question (e.g. "name").</summary>
        public string Value { get; set; } = string.Empty;
        public string? Label { get; set; }

        /// <summary>Question names, comma-separated.</summary>
        public string Fields { get; set; } = string.Empty;
    }

    /// <summary>One version of a licence in its history (oldest first): number, validity, carried values.</summary>
    public class LicenceHistoryEntryDto
    {
        public Guid Id { get; set; }
        public string LicenceNumber { get; set; } = string.Empty;
        public string? EarlierNumber { get; set; }
        public int Version { get; set; }
        public string? SubjectNumber { get; set; }
        public DateTime IssuedOn { get; set; }
        public DateTime ValidFrom { get; set; }
        public DateTime? ValidTo { get; set; }
        public LicenceStatus Status { get; set; }
        public bool IsImported { get; set; }

        /// <summary>A renewal, a change, an extension or the first issue / import.</summary>
        public string Kind { get; set; } = string.Empty;
        public JsonObject? Values { get; set; }
    }
}
