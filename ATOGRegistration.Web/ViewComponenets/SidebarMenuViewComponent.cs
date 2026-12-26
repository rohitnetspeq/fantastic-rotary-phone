using Microsoft.AspNetCore.Mvc;
using ATOGRegistration.Application.DTOs.PermissionMatrix;
using ATOGRegistration.Web.Services.Menu;

namespace ATOGRegistration.Web.ViewComponents
{
    public class MenuNode
    {
        public MenuItemDto Item { get; set; } = new();
        public string? Href { get; set; }
        public bool IsActive { get; set; }
        public List<MenuNode> Children { get; set; } = new();
    }

    public class SidebarMenuViewModel
    {
        public bool IsAuthenticated { get; set; }
        public List<MenuNode> Nodes { get; set; } = new();
    }

    public class SidebarMenuViewComponent : ViewComponent
    {
        private readonly IMenuProvider _menuProvider;

        public SidebarMenuViewComponent(IMenuProvider menuProvider)
        {
            _menuProvider = menuProvider;
        }

        /// <param name="context">Which menu to show: Admin, HQ, District, College...</param>
        public async Task<IViewComponentResult> InvokeAsync(string? context = null)
        {
            var model = new SidebarMenuViewModel
            {
                IsAuthenticated = UserClaimsPrincipal.Identity?.IsAuthenticated == true
            };

            if (!model.IsAuthenticated)
            {
                return View(model);
            }

            var items = await _menuProvider.GetMenuAsync(context ?? "Admin");

            model.Nodes = items.Select(ToNode).ToList();

            MarkActive(model.Nodes, Normalize(Request.Path.Value));

            return View(model);
        }

        private MenuNode ToNode(MenuItemDto item)
        {
            var node = new MenuNode { Item = item };

            if (string.IsNullOrEmpty(item.ComponentName) &&
                !string.IsNullOrEmpty(item.Url) &&
                item.Url.StartsWith('/'))
            {
                // "~" + "/Permission/Groups" keeps working when the site runs under a virtual directory
                node.Href = Url.Content("~" + item.Url);
            }

            node.Children = item.Children.Select(ToNode).ToList();

            return node;
        }

        /// <summary>
        /// Highlights ONE item: the one whose URL is the longest match for the current page.
        /// "/Permission/Groups" beats "/Permission" on the groups page, and a sub-page such as
        /// "/Permission/ManageGroup" still highlights "/Permission". Groups are highlighted
        /// when one of their children is.
        /// </summary>
        private static void MarkActive(List<MenuNode> nodes, string currentPath)
        {
            var best = Flatten(nodes)
                .Where(n => string.IsNullOrEmpty(n.Item.ComponentName)
                            && !string.IsNullOrEmpty(n.Item.Url)
                            && n.Children.Count == 0
                            && Matches(Normalize(n.Item.Url), currentPath))
                .OrderByDescending(n => Normalize(n.Item.Url).Length)
                .FirstOrDefault();

            if (best != null)
            {
                best.IsActive = true;
            }

            foreach (var group in nodes.Where(n => n.Children.Count > 0))
            {
                group.IsActive = group.Children.Any(c => c.IsActive);
            }
        }

        /// <summary>
        /// Lower-cases, drops the query string, a trailing "/" and a trailing "/index",
        /// so "/Permission/Index/", "/Permission" and "/permission?x=1" all become "/permission".
        /// The site root becomes an empty string.
        /// </summary>
        private static string Normalize(string? url)
        {
            if (string.IsNullOrWhiteSpace(url)) return string.Empty;

            var path = url;
            var cut = path.IndexOfAny(new[] { '?', '#' });
            if (cut >= 0) path = path[..cut];

            path = path.TrimEnd('/').ToLowerInvariant();

            if (path.EndsWith("/index"))
            {
                path = path[..^"/index".Length];
            }

            return path;
        }

        private static bool Matches(string itemPath, string currentPath)
        {
            // the site root matches only the site root itself
            if (itemPath.Length == 0) return currentPath.Length == 0;

            return currentPath == itemPath || currentPath.StartsWith(itemPath + "/");
        }

        private static IEnumerable<MenuNode> Flatten(IEnumerable<MenuNode> nodes)
        {
            foreach (var node in nodes)
            {
                yield return node;

                foreach (var child in Flatten(node.Children))
                {
                    yield return child;
                }
            }
        }
    }
}