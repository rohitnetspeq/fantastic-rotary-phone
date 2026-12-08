using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Mvc.Rendering;
using System.Text;
using System.Text.Encodings.Web;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Web.HtmlHelpers
{
    public static class PagingHelper
    {
        public static IHtmlContent PageLinks(this IHtmlHelper html, PaginatedResult pagingInfo, Func<int, string> pageUrl, string dropdowncssclass = "", string labelcssclass = "pager-label")
        {
            StringBuilder result = new StringBuilder();
            int prevPageNo, nextPageNo, lastPageNo;
            prevPageNo = pagingInfo.Page > 1 ? (pagingInfo.Page - 1) : 1;
            nextPageNo = pagingInfo.Page < pagingInfo.TotalPages ? (pagingInfo.Page + 1) : pagingInfo.Page;
            lastPageNo = pagingInfo.TotalPages;

            result.Append("&nbsp;<label class= page-size-label '" + labelcssclass + "'>Page Size:</label>");
            result.Append("&nbsp;&nbsp;<select class='page-size " + dropdowncssclass + "'>");

            if (pagingInfo.PageSize == 10)
            {
                result.Append("<option value='10' selected='selected'>10</option>");
                result.Append("<option value='20'>20</option>");
                result.Append("<option value='30'>30</option>");
                result.Append("<option value='50'>50</option>");
            }
            else if (pagingInfo.PageSize == 20)
            {
                result.Append("<option value='10'>10</option>");
                result.Append("<option value='20' selected='selected'>20</option>");
                result.Append("<option value='30'>30</option>");
                result.Append("<option value='50'>50</option>");
            }
            else if (pagingInfo.PageSize == 30)
            {
                result.Append("<option value='10'>10</option>");
                result.Append("<option value='20'>20</option>");
                result.Append("<option value='30' selected='selected'>30</option>");
                result.Append("<option value='50'>50</option>");
            }
            else if (pagingInfo.PageSize == 50)
            {
                result.Append("<option value='10'>10</option>");
                result.Append("<option value='20'>20</option>");
                result.Append("<option value='30'>30</option>");
                result.Append("<option value='50' selected='selected'>50</option>");
            }
            result.Append("</select>&nbsp;&nbsp;&nbsp;");
            TagBuilder tagFirst = new TagBuilder("a");
            if (pagingInfo.Page == 1)
            {
                tagFirst.Attributes.Add("href", "");
                tagFirst.AddCssClass("ns-page-link-disabled");
            }
            else
            {
                tagFirst.Attributes.Add("href", pageUrl(1));
                tagFirst.AddCssClass("ns-page-link");
            }
            tagFirst.AddCssClass("fa fa-step-backward");
            using (var writer = new StringWriter())
            {
                tagFirst.WriteTo(writer, HtmlEncoder.Default);
                result.Append(writer.ToString());
            }

            TagBuilder tagPrev = new TagBuilder("a");
            if (pagingInfo.Page == 1)
            {
                tagPrev.MergeAttribute("href", "");
                tagPrev.AddCssClass("ns-page-link-disabled");
            }
            else
            {
                tagPrev.MergeAttribute("href", pageUrl(prevPageNo));
                tagPrev.AddCssClass("ns-page-link");
            }
            tagPrev.AddCssClass("fa fa-chevron-left");
            using (var writer = new StringWriter())
            {
                tagPrev.WriteTo(writer, HtmlEncoder.Default);
                result.Append(writer.ToString());
            }

            result.Append("&nbsp;<label class='" + labelcssclass + "'>Page</label>");
            result.Append("&nbsp;&nbsp;<select class='page-number " + dropdowncssclass + "'>");
            for (int i = 1; i <= pagingInfo.TotalPages; i++)
            {
                if (i == pagingInfo.Page)
                {
                    result.Append("<option value='" + i + "' selected='selected'>" + i + "</option>");
                }
                else
                {
                    result.Append("<option value='" + i + "' >" + i + "</option>");
                }
            }
            result.Append("</select>");
            result.Append("&nbsp;&nbsp;<label class='" + labelcssclass + "'>of</label>");
            result.Append("&nbsp;&nbsp;<label class='" + labelcssclass + "'>" + pagingInfo.TotalPages + "</label>&nbsp;&nbsp;");

            TagBuilder tagNext = new TagBuilder("a");
            if (pagingInfo.Page == pagingInfo.TotalPages)
            {
                tagNext.MergeAttribute("href", "");
                tagNext.AddCssClass("ns-page-link-disabled");
            }
            else
            {
                tagNext.MergeAttribute("href", pageUrl(nextPageNo));
                tagNext.AddCssClass("ns-page-link");
            }
            tagNext.AddCssClass("fa fa-chevron-right");
            using (var writer = new StringWriter())
            {
                tagNext.WriteTo(writer, HtmlEncoder.Default);
                result.Append(writer.ToString());
            }

            TagBuilder tagLast = new TagBuilder("a");
            if (pagingInfo.Page  == lastPageNo)
            {
                tagLast.MergeAttribute("href", "");
                tagLast.AddCssClass("ns-page-link-disabled");
            }
            else
            {
                tagLast.MergeAttribute("href", pageUrl(lastPageNo));
                tagLast.AddCssClass("ns-page-link");
            }
            tagLast.AddCssClass("fa fa-step-forward");
            using (var writer = new StringWriter())
            {
                tagLast.WriteTo(writer, HtmlEncoder.Default);
                result.Append(writer.ToString());
            }
            return new HtmlString(result.ToString());
        }
    }
}
