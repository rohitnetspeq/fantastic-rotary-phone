using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ATOGRegistration.DynamicDashboard.Contracts.DTOs.Filters
{
    public class SaveDashboardFilterConfigDto
    {
        public long DashboardID { get; set; }
        public string? FilterConfig { get; set; }
    }
}
