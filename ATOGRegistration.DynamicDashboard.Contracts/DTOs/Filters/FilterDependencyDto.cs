using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ATOGRegistration.DynamicDashboard.Contracts.DTOs.Filters
{
    public class FilterDependencyDto
    {
        public string FilterKey { get; set; } = string.Empty;
        public string ParameterKey { get; set; } = string.Empty;
        public bool Required { get; set; } = true;
    }
}
