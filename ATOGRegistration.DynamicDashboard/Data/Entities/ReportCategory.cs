using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ATOGRegistration.DynamicDashboard.Data.Entities
{
	internal class ReportCategory
	{
		public long ReportCategoryID { get; set; }
		public string Name { get; set; } = default!;

		public ICollection<ReportDefinition> Reports { get; set; } = new List<ReportDefinition>();
	}
}
