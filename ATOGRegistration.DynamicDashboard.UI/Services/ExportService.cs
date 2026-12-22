using ClosedXML.Excel;
using CsvHelper;
using CsvHelper.Configuration;
using ATOGRegistration.DynamicDashboard.UI.Services.Abstractions;
using System.Globalization;
using System.Text;

namespace ATOGRegistration.DynamicDashboard.UI.Services
{
    internal class ExportService : IExportService
    {
        public byte[] GenerateExcel<T>(
            IEnumerable<T> data,
            string sheetName = "Data")
        {
            using var workbook = new XLWorkbook();

            var worksheet = workbook.Worksheets.Add(sheetName);
            worksheet.Cell(1, 1).InsertTable(data);
            worksheet.Columns().AdjustToContents();

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);

            return stream.ToArray();
        }

        public byte[] GenerateCsv<T>(IEnumerable<T> data)
        {
            using var writer = new StringWriter(CultureInfo.InvariantCulture);

            using (var csv = new CsvWriter(writer, new CsvConfiguration(CultureInfo.InvariantCulture)
            {
                HasHeaderRecord = true
            }))
            {
                csv.WriteRecords(data);
            }

            return new UTF8Encoding(encoderShouldEmitUTF8Identifier: true)
                .GetBytes(writer.ToString());
        }
    }
}
