using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ATOGRegistration.DynamicDashboard.Contracts.DTOs.DrillDown
{
    public class DrillDownRequestDto
    {
        public long DashboardID { get; set; }
        public long DashboardWidgetID { get; set; }
        public List<string> ActionPath { get; set; } = [];
    }
}
