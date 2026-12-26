using Ganss.Xss;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Web.Utilities;

namespace ATOGRegistration.Web.Controllers
{
    //[Authorize]
    public class EmployeeController : Controller
    {

        private readonly IHttpService _httpService;
        private IWebHostEnvironment _hostingEnvironment;

        public EmployeeController(IHttpService httpService, IWebHostEnvironment webHostEnvironment)
        {
            this._httpService = httpService;
            _hostingEnvironment = webHostEnvironment;
        }
        public async Task<IActionResult> Index(int PageNo = 1, int PageSize = 10, string SearchTerm = "")
        {
            var response = await _httpService.GetAsync<ApiResponseDto<PaginatedResult<EmployeeListItemDto>>>($"api/employee/paged?PageNo={PageNo}&PageSize={PageSize}&SearchTerm={SearchTerm}");
            var payload = response?.Data ?? PaginatedResult<EmployeeListItemDto>.Create(Array.Empty<EmployeeListItemDto>(), 0, PageNo, PageSize);

            if (IsAjaxRequest(Request))
            {
                return PartialView("_pvEmployee", payload);
            }
            return View(payload);
        }
        public async Task<IActionResult> Add()
        {
            var model = new EmployeeManageDto();
            var designations = await _httpService.GetAsync<ApiResponseDto<IEnumerable<DesignationListItemDto>>>($"api/designation/list");

            model.DesignationLists = designations!.Data!;
            return View(model);
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Add(EmployeeManageDto model)
        {
            if (model.UploadFile != null)
            {
                var allowedTypes = new FileHelper.FileType[] { FileHelper.FileType.Image, FileHelper.FileType.PDF };
                var file_validation = FileHelper.CheckUploadFile(model.UploadFile, allowedTypes, 2);
                if (file_validation.IsSuccess)
                {
                    var file_result = FileHelper.SaveFile(model.UploadFile, _hostingEnvironment.WebRootPath, "uploads/employee");
                    if (file_result.IsSuccess)
                    {
                        model.Employee.EmployeeFile = file_result.Message;
                    }
                    else
                    {
                        ModelState.AddModelError("UploadFile", file_result.Message ?? "Error while saving file");
                    }
                }
                else
                {
                    ModelState.AddModelError("UploadFile", file_validation.Message ?? "Invalid file");
                }
            }
            if (ModelState.IsValid)
            {
                var sanitizer = new HtmlSanitizer();

                model.Employee.EmployeeProfile = sanitizer.Sanitize(model.Employee.EmployeeProfile!);
                model.Employee.LastUpdatedBy = "Web Update";
                var response = await _httpService.PostAsync<ApiResponseDto<string>>($"api/employee/save", model.Employee);

                TempData["Type"] = response!.Success ? "success" : "error";
                TempData["Message"] = response!.Message;

                return RedirectToAction("index", "employee");
            }
            var designations = await _httpService.GetAsync<ApiResponseDto<IEnumerable<DesignationListItemDto>>>($"api/designation/list");
            model.DesignationLists = designations!.Data!;
            return View(model);
        }
        public async Task<IActionResult> Edit(int id)
        {
            var model = new EmployeeManageDto();
            var designations = await _httpService.GetAsync<ApiResponseDto<IEnumerable<DesignationListItemDto>>>($"api/designation/list");
            var employee = await _httpService.GetAsync<ApiResponseDto<EmployeeListItemDto>>($"api/employee/getbyid/{id}");

            model.DesignationLists = designations!.Data!;
            model.Employee = new utblEmployee()
            {
                EmployeeID = employee!.Data!.EmployeeID,
                EmployeeName = employee.Data.EmployeeName,
                EmployeeAddress = employee.Data.EmployeeAddress,
                EmployeeContact = employee.Data.EmployeeContact,
                EmployeeEmail = employee.Data.EmployeeEmail,
                EmpStatus = employee.Data.EmpStatus,
                DesignationID = employee.Data.DesignationID,
                EmployeePhoto = employee.Data.EmployeePhoto,
                EmployeeProfile = employee.Data.EmployeeProfile,
                EmployeeFile = employee.Data.EmployeeFile
            };
            return View(model);
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(EmployeeManageDto model)
        {
            if (model.UploadFile != null)
            {
                var allowedTypes = new FileHelper.FileType[] { FileHelper.FileType.Image, FileHelper.FileType.PDF };
                var file_validation = FileHelper.CheckUploadFile(model.UploadFile, allowedTypes, 2);
                if (file_validation.IsSuccess)
                {
                    var file_result = FileHelper.SaveFile(model.UploadFile, _hostingEnvironment.WebRootPath, "uploads/employee");
                    if (file_result.IsSuccess)
                    {
                        if (!string.IsNullOrEmpty(model.Employee.EmployeeFile))
                        {
                            var delete_file_result = FileHelper.DeleteFile(_hostingEnvironment.WebRootPath, model.Employee.EmployeeFile);
                        }

                        model.Employee.EmployeeFile = file_result.Message;
                    }
                    else
                    {
                        ModelState.AddModelError("UploadFile", file_result.Message ?? "Error while saving file");
                    }
                }
                else
                {
                    ModelState.AddModelError("UploadFile", file_validation.Message ?? "Invalid file");
                }
            }
            if (ModelState.IsValid)
            {
                var sanitizer = new HtmlSanitizer();

                model.Employee.EmployeeProfile = sanitizer.Sanitize(model.Employee.EmployeeProfile!);
                model.Employee.LastUpdatedBy = "Web Update";
                var response = await _httpService.PostAsync<ApiResponseDto<string>>($"api/employee/save", model.Employee);

                TempData["Type"] = response!.Success ? "success" : "error";
                TempData["Message"] = response!.Message;

                return RedirectToAction("index", "employee");
            }
            var designations = await _httpService.GetAsync<ApiResponseDto<IEnumerable<DesignationListItemDto>>>($"api/designation/list");
            model.DesignationLists = designations!.Data!;
            return View(model);
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            var response = await _httpService.DeleteAsync<ApiResponseDto<string>>($"api/employee/delete/{id}");

            TempData["Type"] = response!.Success ? "success" : "error";
            TempData["Message"] = response!.Message;

            return RedirectToAction("index", "employee");
        }

        public bool IsAjaxRequest(HttpRequest request)
        {
            if (request == null)
                throw new ArgumentNullException(nameof(request));

            if (request.Headers != null)
                return request.Headers["X-Requested-With"] == "XMLHttpRequest";
            return false;
        }
        public async Task<IActionResult> Profile(int id)
        {
            var employee = await _httpService.GetAsync<ApiResponseDto<EmployeeListItemDto>>($"api/employee/getbyid/{id}");
            return View(employee!.Data);
        }
        public async Task<IActionResult> DownloadFile(string path, bool download = false)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return StatusCode(404, new { message = "Document file path not found." });
            }

            // Ensure file path is safe
            string relativeFilePath = path.Replace('\\', '/').TrimStart('/');
            if (relativeFilePath.Contains(".."))
            {
                return StatusCode(500, new { message = "Invalid file path." });
            }

            // Apply authorization login for file access for that user
            ////

            // Build physical path from secure uploads directory
            string uploadsRoot = Path.Combine(_hostingEnvironment.ContentRootPath, "wwwroot");
            string fullPath = Path.Combine(uploadsRoot, relativeFilePath);

            if (!System.IO.File.Exists(fullPath))
            {
                return StatusCode(404, new { message = "File does not exist." });
            }

            string extension = Path.GetExtension(fullPath).ToLowerInvariant();
            string contentType = FileHelper.GetContentType(extension);
            if (string.IsNullOrEmpty(contentType))
            {
                return StatusCode(500, new { message = "Unsupported file format." });
            }

            string downloadFileName = "DownloadFileName"; // Filename setting

            if (download)
            {
                byte[] fileBytes = await System.IO.File.ReadAllBytesAsync(fullPath);
                return File(fileBytes, contentType, downloadFileName);
            }

            // Metadata
            Response.Headers.Add("X-File-Name", downloadFileName!);
            Response.Headers.Add("X-File-Size", System.IO.File.ReadAllBytes(fullPath).Length.ToString());
            Response.Headers.Add("X-File-Type", contentType);

            // IMPORTANT for JS access
            Response.Headers.Add(
                "Access-Control-Expose-Headers",
                "X-File-Name, X-File-Size, X-File-Type, Content-Disposition"
            );

            // Stream file back to client
            var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read);

            Response.Headers.Add("Content-Disposition", $"inline; filename=\"{downloadFileName}\"");

            return File(stream, contentType);
        }
    }
}
