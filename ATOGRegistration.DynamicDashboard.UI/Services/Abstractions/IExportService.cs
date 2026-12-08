namespace ATOGRegistration.DynamicDashboard.UI.Services.Abstractions
{
    public interface IExportService
    {
        byte[] GenerateExcel<T>(IEnumerable<T> data, string sheetName = "Data");
        byte[] GenerateCsv<T>(IEnumerable<T> data);
    }
}
