namespace ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Report
{
	public class MatrixRowResult
	{
		public Dictionary<string, object?> RowDimensions { get; set; } = new(StringComparer.OrdinalIgnoreCase);
		public Dictionary<string, decimal> Cells { get; set; } = new(StringComparer.OrdinalIgnoreCase);
		public Dictionary<string, decimal> RowGrandTotals { get; set; } = new(StringComparer.OrdinalIgnoreCase);
	}
}
