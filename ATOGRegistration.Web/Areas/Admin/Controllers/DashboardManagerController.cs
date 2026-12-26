using Microsoft.AspNetCore.Mvc;

namespace ATOGRegistration.Web.Areas.Admin.Controllers
{
    public class DashboardManagerController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}
