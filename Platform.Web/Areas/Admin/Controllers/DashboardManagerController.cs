using Microsoft.AspNetCore.Mvc;

namespace Platform.Web.Areas.Admin.Controllers
{
    public class DashboardManagerController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}
