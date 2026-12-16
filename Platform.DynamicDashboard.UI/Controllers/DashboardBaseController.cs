using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Platform.DynamicDashboard.UI.Controllers
{
    [Authorize]
    public abstract class DashboardBaseController : Controller
    {
        protected bool IsAjaxRequest()
        {
            return Request.Headers["X-Requested-With"] == "XMLHttpRequest";
        }
    }
}
