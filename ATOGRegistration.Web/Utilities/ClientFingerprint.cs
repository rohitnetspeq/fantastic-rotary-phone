using System.Security.Cryptography;
using System.Text;

namespace ATOGRegistration.Web.Utilities
{
    public static class ClientFingerprint
    {
        // ties the session to the browser it was issued on, so a copied cookie
        // won't work elsewhere. using User-Agent instead of IP since IP shifts on mobile data
        public static string Generate(HttpRequest request)
        {
            var userAgent = request.Headers["User-Agent"].ToString();
            var bytes = Encoding.UTF8.GetBytes(userAgent);
            var hash = SHA256.HashData(bytes);
            return Convert.ToBase64String(hash);
        }
    }
}
