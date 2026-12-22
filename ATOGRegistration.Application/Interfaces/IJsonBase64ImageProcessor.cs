using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ATOGRegistration.Application.Interfaces
{
    public interface IJsonBase64ImageProcessor
    {
        /// <summary>
        /// Process JSON string and replace base64 images with file URLs
        /// </summary>
        Task<string> ProcessJsonAsync(string jsonContent, string folder = "forms");

        /// <summary>
        /// Process a JSON object and replace base64 images with file URLs
        /// </summary>
        Task<T> ProcessJsonObjectAsync<T>(T jsonObject, string folder = "forms") where T : class;

        /// <summary>
        /// Check if JSON contains any base64 images
        /// </summary>
        bool ContainsBase64Images(string jsonContent);

        /// <summary>
        /// Count the number of base64 images in JSON
        /// </summary>
        int CountBase64Images(string jsonContent);
    }
}
