using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ATOGRegistration.DynamicDashboard.Contracts.DTOs.DrillDown
{
    using System.Text.Json;

    namespace ATOGRegistration.DynamicDashboard.Contracts.DTOs.DrillDown
    {
        public class DrillDownTargetDto
        {
            public string Type { get; set; } = string.Empty;

            public string? Title { get; set; }

            // Inline visualization
            public string? WidgetType { get; set; }

            public string? DataProviderKey { get; set; }

            public JsonElement? Config { get; set; }

            // Existing master widget
            public long? WidgetId { get; set; }

            // Application page
            public string? Url { get; set; }

            // Another dashboard
            public long? DashboardId { get; set; }

            // Navigation behaviour
            public string OpenIn { get; set; } = "sameTab";
        }
    }
}
