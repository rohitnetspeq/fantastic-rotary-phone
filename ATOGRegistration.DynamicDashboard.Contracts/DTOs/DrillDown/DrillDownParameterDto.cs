using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace ATOGRegistration.DynamicDashboard.Contracts.DTOs.DrillDown
{
    public class DrillDownParameterDto
    {
        public string Key { get; set; } = string.Empty;

        public string Source { get; set; } = string.Empty;

        public string? Path { get; set; }

        public JsonElement? Value { get; set; }

        public bool Required { get; set; }

        public bool Locked { get; set; }
    }
}
