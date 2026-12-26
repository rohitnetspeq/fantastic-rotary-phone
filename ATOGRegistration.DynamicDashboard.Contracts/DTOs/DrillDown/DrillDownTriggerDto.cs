using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ATOGRegistration.DynamicDashboard.Contracts.DTOs.DrillDown
{
    public class DrillDownTriggerDto
    {
        public string Type { get; set; } = string.Empty;

        public string? Key { get; set; }
        public string? WidgetType { get; set; }
    }
}
