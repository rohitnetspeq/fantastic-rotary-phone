using Microsoft.AspNetCore.WebUtilities;
using System.Globalization;
using ATOGRegistration.DynamicDashboard.Contracts;

namespace ATOGRegistration.DynamicDashboard.UI.Services
{
    internal static class ApiQueryStringBuilder
    {
        public static string AddFilterQuery(string url, FilterQuery query)
        {
            ArgumentNullException.ThrowIfNull(query);

            var parameters = new Dictionary<string, string?>
            {
                ["PageNo"] = query.PageNo.ToString(CultureInfo.InvariantCulture),
                ["PageSize"] = query.PageSize.ToString(CultureInfo.InvariantCulture),
            };

            if (!string.IsNullOrWhiteSpace(query.SearchTerm))
            {
                parameters["SearchTerm"] = query.SearchTerm.Trim();
            }

            return QueryHelpers.AddQueryString(url, parameters);
        }
    }
}
