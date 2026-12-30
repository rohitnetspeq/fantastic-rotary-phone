namespace ATOGRegistration.Application.DTOs
{
    /// <summary>The values of a choices query parameter: "12", "12,15" or a multi-select's "[12,15]" / ["a","b"].</summary>
    public static class MasterChoiceQuery
    {
        public static List<string> Values(string? text) =>
            (text ?? string.Empty).Trim().TrimStart('[').TrimEnd(']')
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(v => v.Trim('"', '\'').Trim())
                .Where(v => v.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(200)
                .ToList();
    }
}
