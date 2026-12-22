using Microsoft.EntityFrameworkCore;
using ATOGRegistration.DynamicDashboard.Data;

namespace ATOGRegistration.DynamicDashboard.Extensions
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
