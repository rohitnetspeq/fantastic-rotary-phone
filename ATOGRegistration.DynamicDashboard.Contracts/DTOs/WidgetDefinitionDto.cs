using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ATOGRegistration.DynamicDashboard.Contracts.DTOs
{
    public class WidgetDefinitionDto
    {
        public long WidgetID { get; set; }

        public string WidgetName { get; set; } = string.Empty;

        public string WidgetType { get; set; } = string.Empty;

        public string DataProviderKey { get; set; } = string.Empty;

        public string? DefaultConfig { get; set; }
    }
}
