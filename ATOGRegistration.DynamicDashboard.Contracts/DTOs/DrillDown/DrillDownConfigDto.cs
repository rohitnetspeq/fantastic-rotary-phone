using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ATOGRegistration.DynamicDashboard.Contracts.DTOs.DrillDown
{
    public class DrillDownConfigDto
    {
        public bool Enabled { get; set; }

        public List<DrillDownActionDto> Actions { get; set; } = [];
    }
}
