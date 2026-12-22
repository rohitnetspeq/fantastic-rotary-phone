using ATOGRegistration.DynamicDashboard.Contracts.DTOs.Filters;
using ATOGRegistration.DynamicDashboard.Data;
using System.Text.Json;
using ATOGRegistration.DynamicDashboard.Contracts.Response;
using Microsoft.EntityFrameworkCore;

namespace ATOGRegistration.DynamicDashboard.Services
{
    internal sealed class DashboardFilterConfigurationValidator
    {
        private readonly DynamicDashboardDbContext _context;

        private const int MaxFilters = 100;

        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        private static readonly HashSet<string> ReservedKeys = new(StringComparer.OrdinalIgnoreCase)
        {
            "__proto__", "constructor", "prototype",
            "pageNo", "pageSize", "sortBy", "sortDirection"
        };

        public DashboardFilterConfigurationValidator(DynamicDashboardDbContext context)
        {
            _context = context;
        }

        public async Task<Result> ValidateAsync(string? configuration, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(configuration))
                return Result.Succeed("No filter configuration supplied.");

            try
            {
                var config = JsonSerializer.Deserialize<DashboardFilterConfigDto>(configuration, JsonOptions);

                if (config is null || config.Filters is null)
                    return Result.Fail("Invalid dashboard filter configuration.");

                if (config.Filters.Count > MaxFilters)
                    return Result.Fail($"A dashboard cannot contain more than {MaxFilters} filters.");

                if (config.Enabled && !config.Filters.Any(x => x is not null && x.Enabled))
                    return Result.Fail("At least one enabled filter is required.");

                var filters = new Dictionary<string, DashboardFilterDto>(StringComparer.OrdinalIgnoreCase);

                foreach (var filter in config.Filters)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (filter is null || !IsValidKey(filter.Key))
                        return Result.Fail("A valid filter key is required.");

                    if (!filters.TryAdd(filter.Key, filter))
                        return Result.Fail($"Duplicate filter key '{filter.Key}'.");

                    if (!filter.Enabled)
                        continue;

                    if (string.IsNullOrWhiteSpace(filter.Label))
                        return FilterError(filter, "Display label is required.");

                    if (filter.Type is not ("dropdown" or "search"))
                        return FilterError(filter, "Unsupported filter type.");

                    if (filter.Options is null || filter.DependsOn is null)
                        return FilterError(filter, "Invalid options or dependencies.");
                }

                foreach (var filter in filters.Values.Where(x => x.Enabled))
                {
                    var validation = await ValidateFilterAsync(filter, filters, cancellationToken);

                    if (!validation.IsSuccess)
                        return validation;
                }

                var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var filter in filters.Values.Where(x => x.Enabled))
                {
                    if (HasCircularDependency(filter.Key, filters, visiting, visited))
                        return FilterError(filter, "Circular filter dependency detected.");
                }

                return Result.Succeed("Dashboard filter configuration is valid.");
            }
            catch (JsonException)
            {
                return Result.Fail("Invalid dashboard filter configuration JSON.");
            }
        }

        private async Task<Result> ValidateFilterAsync(
            DashboardFilterDto filter,
            Dictionary<string, DashboardFilterDto> filters,
            CancellationToken cancellationToken)
        {
            if (filter.Type == "search")
            {
                if (!string.IsNullOrWhiteSpace(filter.DataProviderKey) ||
                    !string.IsNullOrWhiteSpace(filter.SearchKey) ||
                    filter.Options.Count > 0 || filter.DependsOn.Count > 0)
                {
                    return FilterError(filter, "Text search filters cannot define dropdown options or dependencies.");
                }

                return Result.Succeed();
            }

            if (string.IsNullOrWhiteSpace(filter.DataProviderKey))
                return ValidateStaticOptions(filter);

            if (filter.Options.Count > 0)
                return FilterError(filter, "Static and dynamic options cannot be combined.");

            if (string.IsNullOrWhiteSpace(filter.ValueField) ||
                string.IsNullOrWhiteSpace(filter.TextField))
            {
                return FilterError(filter, "Value and text field mappings are required.");
            }

            var provider = await _context.DataProviders
                .AsNoTracking()
                .Where(x => x.DataProviderKey == filter.DataProviderKey && x.IsActive)
                .Select(x => new { x.SupportedFilters })
                .FirstOrDefaultAsync(cancellationToken);

            if (provider is null)
                return FilterError(filter, $"Data provider '{filter.DataProviderKey}' does not exist or is inactive.");

            var supportedFilters = (provider.SupportedFilters ?? [])
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var parameterKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (!string.IsNullOrWhiteSpace(filter.SearchKey))
            {
                if (!IsValidKey(filter.SearchKey) || !supportedFilters.Contains(filter.SearchKey))
                    return FilterError(filter, $"Search parameter '{filter.SearchKey}' is not supported by the data provider.");

                parameterKeys.Add(filter.SearchKey);
            }

            foreach (var dependency in filter.DependsOn)
            {
                if (dependency is null || !IsValidKey(dependency.FilterKey) ||
                    !IsValidKey(dependency.ParameterKey))
                {
                    return FilterError(filter, "Invalid filter dependency.");
                }

                if (string.Equals(filter.Key, dependency.FilterKey, StringComparison.OrdinalIgnoreCase))
                    return FilterError(filter, "A filter cannot depend on itself.");

                if (!filters.TryGetValue(dependency.FilterKey, out var parent) || !parent.Enabled)
                    return FilterError(filter, $"Parent filter '{dependency.FilterKey}' does not exist or is disabled.");

                if (!supportedFilters.Contains(dependency.ParameterKey))
                    return FilterError(filter, $"Dependency parameter '{dependency.ParameterKey}' is not supported by the data provider.");

                if (!parameterKeys.Add(dependency.ParameterKey))
                    return FilterError(filter, $"Duplicate parameter mapping '{dependency.ParameterKey}'.");
            }

            return Result.Succeed();
        }

        private static Result ValidateStaticOptions(DashboardFilterDto filter)
        {
            if (filter.Options.Count == 0)
                return FilterError(filter, "Static options or a data provider are required.");

            if (filter.DependsOn.Count > 0 || !string.IsNullOrWhiteSpace(filter.SearchKey))
                return FilterError(filter, "Cascading and API search require a data provider.");

            var values = new HashSet<string>(StringComparer.Ordinal);

            foreach (var option in filter.Options)
            {
                if (option is null || string.IsNullOrWhiteSpace(option.Value) ||
                    string.IsNullOrWhiteSpace(option.Text))
                {
                    return FilterError(filter, "Each option requires a value and display text.");
                }

                if (!values.Add(option.Value))
                    return FilterError(filter, $"Duplicate option value '{option.Value}'.");
            }

            if (!string.IsNullOrEmpty(filter.DefaultValue) && !values.Contains(filter.DefaultValue))
                return FilterError(filter, "Default value does not exist in the configured options.");

            return Result.Succeed();
        }

        private static bool HasCircularDependency(
            string key,
            Dictionary<string, DashboardFilterDto> filters,
            HashSet<string> visiting,
            HashSet<string> visited)
        {
            if (visited.Contains(key))
                return false;

            if (!visiting.Add(key))
                return true;

            foreach (var dependency in filters[key].DependsOn)
            {
                if (HasCircularDependency(dependency.FilterKey, filters, visiting, visited))
                    return true;
            }

            visiting.Remove(key);
            visited.Add(key);

            return false;
        }

        private static bool IsValidKey(string? key)
        {
            return !string.IsNullOrWhiteSpace(key) &&
                   key == key.Trim() &&
                   !ReservedKeys.Contains(key);
        }

        private static Result FilterError(DashboardFilterDto filter, string message)
        {
            var name = string.IsNullOrWhiteSpace(filter.Label) ? filter.Key : filter.Label;
            return Result.Fail($"Filter '{name}': {message}");
        }
    }
}
