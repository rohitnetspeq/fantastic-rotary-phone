using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Query.SqlExpressions;

namespace ATOGRegistration.DynamicDashboard.Data
{
	public static class SqlJsonFunctions
	{
		[DbFunction("JSON_VALUE", IsBuiltIn = true)]
		public static string? JsonValue(string? expression, [NotParameterized] string path) =>
			throw new NotSupportedException("This method is for EF Core SQL translation only.");

		public static DateTime JsonDateTime(string? value) =>
			throw new NotSupportedException("This method is for EF Core SQL translation only.");

		public static void Register(ModelBuilder modelBuilder)
		{
			var jsonValue = typeof(SqlJsonFunctions).GetMethod(
				nameof(JsonValue), new[] { typeof(string), typeof(string) })!;
			modelBuilder.HasDbFunction(jsonValue).HasName("JSON_VALUE").IsBuiltIn();

			var jsonDateTime = typeof(SqlJsonFunctions).GetMethod(
				nameof(JsonDateTime), new[] { typeof(string) })!;
			modelBuilder.HasDbFunction(jsonDateTime).HasTranslation(arguments =>
				new SqlFunctionExpression(
					"TRY_CONVERT",
					new SqlExpression[] { new SqlFragmentExpression("datetime2"), arguments[0] },
					nullable: true,
					argumentsPropagateNullability: new[] { false, true },
					type: typeof(DateTime),
					typeMapping: null));
		}
	}
}
