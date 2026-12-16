using Microsoft.EntityFrameworkCore;
using Platform.DynamicDashboard.Data;

namespace Platform.DynamicDashboard.Extensions
{
	public static class DynamicReportingModelBuilderExtensions
	{
		public static ModelBuilder UseDynamicReportingJsonFunctions(this ModelBuilder modelBuilder)
		{
			SqlJsonFunctions.Register(modelBuilder);

			return modelBuilder;
		}
	}
}
