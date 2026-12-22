using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Web.Controllers
{
    /// <summary>"My bookings": the officer's booked time (inspections, visits…) made by workflow buttons that book it.</summary>
    public partial class WorkflowTasksController
    {
        [HttpGet]
        public async Task<IActionResult> Appointments(DateTime? from, int? days)
        {
            var start = (from ?? DateTime.Today).Date;
            var length = Math.Clamp(days ?? 31, 1, 366);
            var response = await _httpService.GetAsync<ApiResponseDto<List<WorkflowAppointmentDto>>>(
                $"api/workflow/tasks/appointments?from={start:yyyy-MM-dd}&days={length}");
            ViewData["From"] = start;
            ViewData["Days"] = length;
            if (response is not { Success: true })
                ViewData["Error"] = response?.Message ?? "Your bookings could not be loaded.";
            return View(response?.Data ?? new List<WorkflowAppointmentDto>());
        }
    }
}
