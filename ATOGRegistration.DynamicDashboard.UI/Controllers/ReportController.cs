using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using ClosedXML.Excel;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Report;
using ATOGRegistration.DynamicDashboard.UI.Services.Abstractions;
using System.Globalization;
using System.Text.Json;

namespace ATOGRegistration.DynamicDashboard.UI.Controllers
{
    [Authorize]
    public class ReportController : DashboardBaseController
    {
        private readonly IReportApiClient _reportApiClient;
        private readonly ILogger<ReportController> _logger;

        public ReportController(IReportApiClient reportApiClient, ILogger<ReportController> logger)
        {
            _reportApiClient = reportApiClient;
            _logger = logger;
        }

        public async Task<IActionResult> Index(CancellationToken cancellationToken)
        {
            var response = await _reportApiClient.GetAccessibleReportsAsync(cancellationToken);

            if (response?.Success != true)
            {
                _logger.LogWarning(
                    "Unable to retrieve accessible reports. Message: {Message}",
                    response?.Message);

                return StatusCode(500, new
                {
                    success = false,
                    message = response?.Message ?? "Error fetching reports."
                });
            }

            var reports = response.Data ?? [];

            return IsAjaxRequest()
                ? PartialView("_pvReportListPartial", reports)
                : View(reports);
        }

        public async Task<IActionResult> Details(long id, CancellationToken cancellationToken)
        {
            var response = await _reportApiClient.GetReportAsync(id, cancellationToken);

            if (response?.Success != true || response.Data == null)
            {
                _logger.LogWarning(
                    "Unable to retrieve ReportID {ReportID}. Message: {Message}",
                    id,
                    response?.Message);

                return NotFound(new
                {
                    success = false,
                    message = response?.Message ?? "Report not found or access denied."
                });
            }

            return View("Details", response.Data);
        }

        [HttpPost("Execute/{id:long}")]
        public async Task<IActionResult> Execute(long id, [FromBody] MatrixExecutionRequest? runtimeFilters = null, CancellationToken cancellationToken = default)
        {
            var response = await _reportApiClient.ExecuteReportsAsync(id, runtimeFilters, cancellationToken);

            if (response?.Success != true || response.Data == null)
            {
                _logger.LogWarning(
                    "Unable to retrieve ReportID {ReportID}. Message: {Message}",
                    id,
                    response?.Message);

                return NotFound(new
                {
                    success = false,
                    message = response?.Message ?? "Report not found or access denied."
                });
            }

            return Json(new
            {
                success = true,
                data = response.Data
            });
        }

        [HttpPost]
        public IActionResult ExportExcel([FromBody] ReportExcelExportRequest? request)
        {
            if (request?.Data == null || request.Data.Count == 0)
            {
                return BadRequest(new { message = "No report data was provided for export." });
            }

            var columnCount = request.Data.Max(row => row.Count);
            if (columnCount == 0 || columnCount > 300 || request.Data.Count > 100_000)
            {
                return BadRequest(new { message = "The report is too large to export." });
            }

            using var workbook = new XLWorkbook();
            var worksheet = workbook.Worksheets.Add("Report");
            var lastColumn = columnCount;
            var appliedFilters = (request.AppliedFilters ?? [])
                .Where(filter => !string.IsNullOrWhiteSpace(filter.Label) && !string.IsNullOrWhiteSpace(filter.Value))
                .ToList();
            var dataStartRow = appliedFilters.Count == 0 ? 6 : 7 + appliedFilters.Count;
            var lastDataRow = dataStartRow + request.Data.Count - 1;
            var thinBorder = XLBorderStyleValues.Thin;
            var strongBorder = XLBorderStyleValues.Medium;

            var title = worksheet.Range(1, 1, 2, lastColumn);
            title.Merge();
            worksheet.Cell(1, 1).Value = request.Title ?? "Report";
            title.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            title.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            title.Style.Font.Bold = true;
            title.Style.Font.FontSize = 16;
            title.Style.Font.FontColor = XLColor.FromHtml("#17365D");
            title.Style.Fill.BackgroundColor = XLColor.FromHtml("#EAF1F8");
            title.Style.Border.OutsideBorder = strongBorder;
            title.Style.Border.OutsideBorderColor = XLColor.FromHtml("#64748B");
            worksheet.Row(1).Height = 22;
            worksheet.Row(2).Height = 22;

            var description = worksheet.Range(3, 1, 3, lastColumn);
            description.Merge();
            worksheet.Cell(3, 1).Value = request.Description ?? string.Empty;
            description.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            description.Style.Alignment.WrapText = true;
            description.Style.Font.Italic = true;
            description.Style.Font.FontColor = XLColor.FromHtml("#596579");
            description.Style.Border.OutsideBorder = thinBorder;
            description.Style.Border.OutsideBorderColor = XLColor.FromHtml("#D5DCE5");
            worksheet.Row(3).Height = string.IsNullOrWhiteSpace(request.Description) ? 8 : 24;

            if (appliedFilters.Count > 0)
            {
                var filterHeading = worksheet.Range(4, 1, 4, lastColumn);
                if (lastColumn > 1) filterHeading.Merge();
                worksheet.Cell(4, 1).Value = "Applied filters";
                filterHeading.Style.Font.Bold = true;
                filterHeading.Style.Fill.BackgroundColor = XLColor.FromHtml("#DCE6F1");
                filterHeading.Style.Border.OutsideBorder = thinBorder;
                filterHeading.Style.Border.OutsideBorderColor = XLColor.FromHtml("#D5DCE5");
                worksheet.Row(4).Height = 20;

                for (var index = 0; index < appliedFilters.Count; index++)
                {
                    var row = 5 + index;
                    if (lastColumn == 1)
                    {
                        worksheet.Cell(row, 1).Value = $"{appliedFilters[index].Label}: {appliedFilters[index].Value}";
                    }
                    else
                    {
                        worksheet.Cell(row, 1).Value = appliedFilters[index].Label;
                        worksheet.Cell(row, 2).Value = appliedFilters[index].Value;
                        if (lastColumn > 2) worksheet.Range(row, 2, row, lastColumn).Merge();
                        worksheet.Cell(row, 1).Style.Font.Bold = true;
                        worksheet.Cell(row, 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#F3F6FA");
                    }

                    var filterRow = worksheet.Range(row, 1, row, lastColumn);
                    filterRow.Style.Border.OutsideBorder = thinBorder;
                    filterRow.Style.Border.InsideBorder = thinBorder;
                    filterRow.Style.Border.OutsideBorderColor = XLColor.FromHtml("#D5DCE5");
                    filterRow.Style.Border.InsideBorderColor = XLColor.FromHtml("#D5DCE5");
                    worksheet.Row(row).Height = 19;
                }

                worksheet.Row(5 + appliedFilters.Count).Height = 8;
                worksheet.Row(6 + appliedFilters.Count).Height = 8;
            }
            else
            {
                worksheet.Row(4).Height = 8;
                worksheet.Row(5).Height = 8;
            }

            for (var rowIndex = 0; rowIndex < request.Data.Count; rowIndex++)
            {
                var excelRow = dataStartRow + rowIndex;
                var row = request.Data[rowIndex];
                for (var colIndex = 0; colIndex < columnCount; colIndex++)
                {
                    var cell = worksheet.Cell(excelRow, colIndex + 1);
                    if (colIndex < row.Count) SetCellValue(cell, row[colIndex]);
                    cell.Style.Border.OutsideBorder = thinBorder;
                    cell.Style.Border.OutsideBorderColor = XLColor.FromHtml("#D5DCE5");
                }
            }

            if (request.Matrix)
            {
                var headerEnd = Math.Min(dataStartRow + Math.Max(1, request.HeaderDepth) - 1, lastDataRow);
                for (var row = dataStartRow; row <= headerEnd; row++)
                {
                    var range = worksheet.Range(row, 1, row, lastColumn);
                    range.Style.Font.Bold = true;
                    range.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                    range.Style.Alignment.WrapText = true;
                    range.Style.Fill.BackgroundColor = XLColor.FromHtml("#DCE6F1");
                    range.Style.Border.OutsideBorder = strongBorder;
                    range.Style.Border.InsideBorder = strongBorder;
                    range.Style.Border.OutsideBorderColor = XLColor.FromHtml("#64748B");
                    range.Style.Border.InsideBorderColor = XLColor.FromHtml("#64748B");
                }

                var dimensionCount = Math.Clamp(request.RowDimensionCount, 0, columnCount);
                for (var row = headerEnd + 1; row <= lastDataRow; row++)
                {
                    for (var col = 1; col <= dimensionCount; col++)
                    {
                        var cell = worksheet.Cell(row, col);
                        cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#FFF2CC");
                        cell.Style.Border.OutsideBorder = strongBorder;
                        cell.Style.Border.OutsideBorderColor = XLColor.FromHtml("#64748B");
                    }
                }
            }
            else if (request.Data.Count > 0)
            {
                var headers = worksheet.Range(dataStartRow, 1, dataStartRow, lastColumn);
                headers.Style.Font.Bold = true;
                headers.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                headers.Style.Alignment.WrapText = true;
                headers.Style.Fill.BackgroundColor = XLColor.FromHtml("#DCE6F1");
                headers.Style.Border.OutsideBorder = strongBorder;
                headers.Style.Border.InsideBorder = strongBorder;
                headers.Style.Border.OutsideBorderColor = XLColor.FromHtml("#64748B");
                headers.Style.Border.InsideBorderColor = XLColor.FromHtml("#64748B");

                var groupColumns = (request.GroupColumnIndexes ?? [])
                    .Where(index => index >= 0 && index < columnCount)
                    .Distinct()
                    .ToArray();
                for (var rowIndex = 0; rowIndex < request.Data.Count; rowIndex++)
                {
                    var isGroupStart = rowIndex == 0 || groupColumns.Any(index =>
                        GetCellText(request.Data[rowIndex], index) != GetCellText(request.Data[rowIndex - 1], index));
                    foreach (var columnIndex in groupColumns)
                    {
                        var cell = worksheet.Cell(dataStartRow + rowIndex, columnIndex + 1);
                        cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#FFF2CC");
                        cell.Style.Border.LeftBorder = strongBorder;
                        cell.Style.Border.RightBorder = strongBorder;
                        cell.Style.Border.TopBorder = isGroupStart ? strongBorder : thinBorder;
                        cell.Style.Border.BottomBorder = thinBorder;
                        cell.Style.Border.LeftBorderColor = XLColor.FromHtml("#64748B");
                        cell.Style.Border.RightBorderColor = XLColor.FromHtml("#64748B");
                        if (isGroupStart) cell.Style.Border.TopBorderColor = XLColor.FromHtml("#64748B");
                    }
                }
            }

            foreach (var merge in request.Merges ?? [])
            {
                var startRow = merge.StartRow + dataStartRow;
                var endRow = merge.EndRow + dataStartRow;
                var startColumn = merge.StartColumn + 1;
                var endColumn = merge.EndColumn + 1;
                if (startRow >= 6 && endRow <= lastDataRow && startColumn >= 1 && endColumn <= columnCount &&
                    (endRow > startRow || endColumn > startColumn))
                {
                    worksheet.Range(startRow, startColumn, endRow, endColumn).Merge();
                }
            }

            worksheet.Columns(1, columnCount).AdjustToContents(1, lastDataRow);
            foreach (var column in worksheet.Columns(1, columnCount))
            {
                column.Width = Math.Min(column.Width, 45);
            }

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            var fileName = string.Concat((request.FileName ?? "report").Select(ch =>
                Path.GetInvalidFileNameChars().Contains(ch) ? '-' : ch));
            return File(stream.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"{fileName}.xlsx");
        }

        private static void SetCellValue(IXLCell cell, JsonElement value)
        {
            switch (value.ValueKind)
            {
                case JsonValueKind.Number when value.TryGetInt64(out var integer):
                    cell.Value = integer;
                    break;
                case JsonValueKind.Number when value.TryGetDecimal(out var number):
                    cell.Value = number;
                    break;
                case JsonValueKind.True:
                    cell.Value = true;
                    break;
                case JsonValueKind.False:
                    cell.Value = false;
                    break;
                case JsonValueKind.String:
                    var text = value.GetString() ?? string.Empty;
                    if (TryParseIsoDate(text, out var date))
                    {
                        cell.Value = date;
                        cell.Style.NumberFormat.Format = text.Length == 10
                            ? "dd-mmm-yyyy"
                            : "dd-mmm-yyyy hh:mm:ss.000";
                    }
                    else
                    {
                        cell.Value = text;
                    }
                    break;
                default:
                    cell.Value = value.ToString();
                    break;
            }
        }

        private static bool TryParseIsoDate(string value, out DateTime date)
        {
            date = default;
            if (value.Length < 10 || value[4] != '-' || value[7] != '-')
            {
                return false;
            }

            return DateTime.TryParse(
                value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out date);
        }

        private static string GetCellText(IReadOnlyList<JsonElement> row, int index) =>
            index >= 0 && index < row.Count ? row[index].ToString() : string.Empty;

    }

    public sealed class ReportExcelExportRequest
    {
        public string? Title { get; set; }
        public string? Description { get; set; }
        public string? FileName { get; set; }
        public List<ReportExcelAppliedFilter> AppliedFilters { get; set; } = [];
        public bool Matrix { get; set; }
        public List<List<JsonElement>> Data { get; set; } = [];
        public List<ReportExcelMerge> Merges { get; set; } = [];
        public int HeaderDepth { get; set; } = 1;
        public int RowDimensionCount { get; set; }
        public List<int> GroupColumnIndexes { get; set; } = [];
    }

    public sealed class ReportExcelAppliedFilter
    {
        public string Label { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;
    }

    public sealed class ReportExcelMerge
    {
        public int StartRow { get; set; }
        public int StartColumn { get; set; }
        public int EndRow { get; set; }
        public int EndColumn { get; set; }
    }
}
