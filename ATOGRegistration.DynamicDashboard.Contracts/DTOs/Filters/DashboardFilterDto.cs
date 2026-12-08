using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ATOGRegistration.DynamicDashboard.Contracts.DTOs.Filters
{
    public class DashboardFilterDto
    {
        public string Key { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string Type { get; set; } = "dropdown";
        public bool Enabled { get; set; } = true;
        public string? DefaultValue { get; set; }
        public string? Placeholder { get; set; }
        public string? DataProviderKey { get; set; }
        public string? ValueField { get; set; }
        public string? TextField { get; set; }
        public string? SearchKey { get; set; }
        public List<FilterOptionDto> Options { get; set; } = [];
        public List<FilterDependencyDto> DependsOn { get; set; } = [];
    }
}
