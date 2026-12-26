using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ATOGRegistration.Shared.Models
{
    public class FileResponseDto
    {
        public Stream FileStream { get; set; } = null!;
        public string ContentType { get; set; } = "application/octet-stream";
        public string FileName { get; set; } = "file";
    }
}
