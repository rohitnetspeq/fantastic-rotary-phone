using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Platform.DynamicDashboard.Contracts.DTOs.Filters
{
    public class DashboardFilterConfigDto
    {
        public bool Enabled { get; set; }
        public List<DashboardFilterDto> Filters { get; set; } = [];
    }
}
