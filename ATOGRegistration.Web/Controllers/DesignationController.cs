using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Web.Controllers
{
    [Authorize]
    public class DesignationController : Controller
    {
        private readonly IHttpService _httpService;

        public DesignationController(IHttpService httpService)
        {
            this._httpService = httpService;
        }
        public async Task<IActionResult> Index()
        {
            var response = await _httpService.GetAsync<ApiResponseDto<IEnumerable<DesignationListItemDto>>>($"api/designation/list");
            var payload = response?.Data ?? new List<DesignationListItemDto>();
            return View(payload);
        }
        public IActionResult Add() => View();

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Add(utblMstDesignation model)
        {
            if (ModelState.IsValid)
            {
                model.LastUpdatedBy = "Web Update";
                var response = await _httpService.PostAsync<ApiResponseDto<string>>($"api/designation/save", model);

                TempData["Type"] = response!.Success ? "success" : "error";
                TempData["Message"] = response!.Message;

                return RedirectToAction("index", "designation");
            }
            return View(model);
        }
        public async Task<IActionResult> Edit(int id)
        {
            var payload = await _httpService.GetAsync<ApiResponseDto<DesignationListItemDto>>($"api/designation/getbyid/{id}");
            var model = new utblMstDesignation()
            {
                DesignationID = payload!.Data!.DesignationID,
                DesignationName = payload.Data.DesignationName,
            };
            return View(model);
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(utblMstDesignation model)
        {
            if (ModelState.IsValid)
            {
                model.LastUpdatedBy = "Web Update";
                var response = await _httpService.PostAsync<ApiResponseDto<string>>($"api/designation/save", model);

                TempData["Type"] = response!.Success ? "success" : "error";
                TempData["Message"] = response!.Message;

                return RedirectToAction("index", "designation");
            }
            return View(model);
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            var response = await _httpService.DeleteAsync<ApiResponseDto<string>>($"api/designation/delete/{id}");

            TempData["Type"] = response!.Success ? "success" : "error";
            TempData["Message"] = response!.Message;

            return RedirectToAction("index", "designation");
        }
    }
}
