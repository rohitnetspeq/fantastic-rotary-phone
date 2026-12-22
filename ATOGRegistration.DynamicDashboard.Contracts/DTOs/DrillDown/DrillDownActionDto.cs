using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DrillDown.ATOGRegistration.DynamicDashboard.Contracts.DTOs.DrillDown;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ATOGRegistration.DynamicDashboard.Contracts.DTOs.DrillDown
{
    public class DrillDownActionDto
    {
        public string Id { get; set; } = string.Empty;

        public string Label { get; set; } = string.Empty;

        public bool Enabled { get; set; } = true;

        public DrillDownTriggerDto Trigger { get; set; } = new();

        public DrillDownTargetDto Target { get; set; } = new();

        public List<DrillDownParameterDto> Parameters { get; set; } = [];

        public bool InheritFilters { get; set; } = true;
    }
}
