using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Web.Utilities
{
    public static class FileHelper
    {

        #region File validation
        public static Result CheckUploadFile(IFormFile file, FileType[] allowedFileTypes, int maxSizeMB = 5)
        {
            // Check file naming - do not allow file with dot
            if (file.FileName.Length - file.FileName.Replace(".", "").Length > 1)
            {
                return Result.Fail("Invalid file name, name with [.] not allowed, rename file and try again");
            }
            if (file.Length > 0)
            {
                // Check allowed extension 
                string extension = Path.GetExtension(file.FileName).ToLower();
                bool allowed = false;
                foreach (var filetype in allowedFileTypes)
                {
                    var allowedExtensions = GetAllowedExtensions(filetype);
                    if (allowedExtensions.Contains(extension))
                    {
                        allowed = true;
                    }
                }
                if (!allowed)
                {
                    return Result.Fail($"The file extension '{extension}' is not allowed.");
                }

                // Check file size
                if (file.Length > maxSizeMB * 1024 * 1024)
                {
                    return Result.Fail($"Filesize Error: Maximum allowed size is '{maxSizeMB}' MB.");
                }

                // Check file content
                string fileContentType = file.ContentType; // getting ContentType
                byte[] tempFileBytes = ConvertToBytes(file); // getting filebytes
                bool validFile = false;
                foreach (var filetype in allowedFileTypes)
                {
                    if (!validFile)
                    {
                        validFile = isValidFile(tempFileBytes, filetype, fileContentType);
                    }
                }
                if (!validFile)
                {
                    return Result.Fail("Invalid file or corrupted file.");
                }
                return Result.Succeed();

            }
            return Result.Fail("Error: Invalid file content");
        }
        // Helper function to map extension to content type
        public static string GetContentType(string extension)
        {
            return extension switch
            {
                ".pdf" => "application/pdf",
                ".jpg" => "image/jpeg",
                ".jpeg" => "image/jpeg",
                ".png" => "image/png",
                ".doc" => "application/msword",
                ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                ".xls" => "application/vnd.ms-excel",
                ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                ".txt" => "text/plain",
                _ => null
            };
        }
        private static byte[] ConvertToBytes(IFormFile file)
        {
            using (var memoryStream = new MemoryStream())
            {
                file.OpenReadStream().CopyTo(memoryStream);
                return memoryStream.ToArray();
            }
        }
        private enum ImageFileExtension
        {
            none = 0,
            jpg = 1,
            jpeg = 2,
            bmp = 3,
            gif = 4,
            png = 5
        }
        private enum PDFFileExtension
        {
            none = 0,
            PDF = 1
        }
        public enum FileType
        {
            Image = 1,
            PDF = 2,
            DOC = 3,
            Excel = 4,
        }
        private static string[] GetAllowedExtensions(FileType filetype)
        {
            if (filetype == FileType.Image)
            {
                return new string[] { ".png", ".jpg", ".jpeg", ".bmp", ".gif" };
            }
            else if (filetype == FileType.PDF)
            {
                return new string[] { ".pdf" };
            }
            else if (filetype == FileType.DOC)
            {
                return new string[] { ".doc", ".docx" };
            }
            else if (filetype == FileType.Excel)
            {
                return new string[] { ".xls", ".xlsx" };
            }
            else
            {
                return new string[0];
            }
        }
        private static bool isValidFile(byte[] bytFile, FileType flType, String FileContentType)
        {
            bool isvalid = false;
            if (flType == FileType.Image)
            {
                isvalid = isValidImageFile(bytFile, FileContentType);//we are going call this method
            }
            else if (flType == FileType.PDF)
            {
                isvalid = isValidPDFFile(bytFile, FileContentType);
            }
            else if (flType == FileType.DOC)
            {
                bool isDocx = IsValidModernOfficeDoc(bytFile, FileContentType);
                bool isDoc = IsValidLegacyOfficeDoc(bytFile, FileContentType);

                isvalid = isDoc && isDoc;
            }
            else if (flType == FileType.Excel)
            {
                bool isXlsx = IsValidModernOfficeDoc(bytFile, FileContentType);
                bool isXls = IsValidLegacyOfficeDoc(bytFile, FileContentType);

                isvalid = isXlsx && isXls;
            }
            return isvalid;
        }
        private static bool isValidPDFFile(byte[] bytFile, String FileContentType)
        {
            byte[] chkBytepdf = { 37, 80, 68, 70 };
            bool isvalid = false;

            PDFFileExtension pdffileExtn = PDFFileExtension.none;
            if (FileContentType.Contains("pdf"))
            {
                pdffileExtn = PDFFileExtension.PDF;
            }

            if (pdffileExtn == PDFFileExtension.PDF)
            {
                if (bytFile.Length >= 4)
                {
                    int j = 0;
                    for (Int32 i = 0; i <= 3; i++)
                    {
                        if (bytFile[i] == chkBytepdf[i])
                        {
                            j = j + 1;
                            if (j == 3)
                            {
                                isvalid = true;
                            }
                        }
                    }
                }
            }

            return isvalid;
        }
        private static bool isValidImageFile(byte[] bytFile, String FileContentType)
        {
            bool isvalid = false;

            byte[] chkBytejpg = { 255, 216, 255, 224 };
            byte[] chkBytebmp = { 66, 77 };
            byte[] chkBytegif = { 71, 73, 70, 56 };
            byte[] chkBytepng = { 137, 80, 78, 71 };


            ImageFileExtension imgfileExtn = ImageFileExtension.none;

            if (FileContentType.Contains("jpg") | FileContentType.Contains("jpeg"))
            {
                imgfileExtn = ImageFileExtension.jpg;
            }
            else if (FileContentType.Contains("png"))
            {
                imgfileExtn = ImageFileExtension.png;
            }
            else if (FileContentType.Contains("bmp"))
            {
                imgfileExtn = ImageFileExtension.bmp;
            }
            else if (FileContentType.Contains("gif"))
            {
                imgfileExtn = ImageFileExtension.gif;
            }

            if (imgfileExtn == ImageFileExtension.jpg || imgfileExtn == ImageFileExtension.jpeg)
            {
                if (bytFile.Length >= 4)
                {
                    int j = 0;
                    for (Int32 i = 0; i <= 3; i++)
                    {
                        if (bytFile[i] == chkBytejpg[i])
                        {
                            j = j + 1;
                            if (j == 3)
                            {
                                isvalid = true;
                            }
                        }
                    }
                }
            }


            if (imgfileExtn == ImageFileExtension.png)
            {
                if (bytFile.Length >= 4)
                {
                    int j = 0;
                    for (Int32 i = 0; i <= 3; i++)
                    {
                        if (bytFile[i] == chkBytepng[i])
                        {
                            j = j + 1;
                            if (j == 3)
                            {
                                isvalid = true;
                            }
                        }
                    }
                }
            }


            if (imgfileExtn == ImageFileExtension.bmp)
            {
                if (bytFile.Length >= 4)
                {
                    int j = 0;
                    for (Int32 i = 0; i <= 1; i++)
                    {
                        if (bytFile[i] == chkBytebmp[i])
                        {
                            j = j + 1;
                            if (j == 2)
                            {
                                isvalid = true;
                            }
                        }
                    }
                }
            }

            if (imgfileExtn == ImageFileExtension.gif)
            {
                if (bytFile.Length >= 4)
                {
                    int j = 0;
                    for (Int32 i = 0; i <= 1; i++)
                    {
                        if (bytFile[i] == chkBytegif[i])
                        {
                            j = j + 1;
                            if (j == 3)
                            {
                                isvalid = true;
                            }
                        }
                    }
                }
            }

            return isvalid;
        }

        // Modern Excel & Word Validator (.xlsx and .docx)
        // NOTE: Modern Office files are zipped OpenXML packages. They all start with the ZIP header.
        private static bool IsValidModernOfficeDoc(byte[] fileBytes, string contentType)
        {
            bool isOfficeType = contentType.Contains("officedocument") ||
                                contentType.Contains("word") ||
                                contentType.Contains("excel");

            if (!isOfficeType) return false;

            byte[] zipHeader = { 80, 75, 3, 4 }; // "PK.." (Zip archive header)
            return MatchMagicNumber(fileBytes, zipHeader);
        }

        // Legacy Excel & Word Validator (.xls and .doc - 97-2003 formats)
        private static bool IsValidLegacyOfficeDoc(byte[] fileBytes, string contentType)
        {
            if (!contentType.Contains("msword") && !contentType.Contains("ms-excel")) return false;

            byte[] legacyOfficeHeader = { 208, 207, 17, 224, 161, 177, 26, 225 }; // OLE Compound File header
            return MatchMagicNumber(fileBytes, legacyOfficeHeader);
        }
        private static bool MatchMagicNumber(byte[] fileBytes, byte[] requiredMagicNumber)
        {
            if (fileBytes == null || fileBytes.Length < requiredMagicNumber.Length) return false;
            return fileBytes.AsSpan(0, requiredMagicNumber.Length).SequenceEqual(requiredMagicNumber);
        }
        #endregion

        #region File operation
        public static Result SaveFile(IFormFile file, string serverRootPath, string destinationfolder, string? filename = null)
        {
            try
            {
                string name = Guid.NewGuid().ToString();
                string FileExtension = Path.GetExtension(file.FileName);
                if (string.IsNullOrEmpty(filename))
                {
                    filename = name + FileExtension;
                }
                else
                {
                    filename += FileExtension;
                }

                var directory = Path.Combine(serverRootPath, destinationfolder);
                //Check if directory exist
                if (!Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory); //Create directory if it doesn't exist
                }
                var path = Path.Combine(serverRootPath, directory, filename);
                using (Stream fileStream = new FileStream(path, FileMode.Create))
                {
                    file.CopyTo(fileStream);
                }
                return Result.Succeed($"/{destinationfolder}/{filename}");
            }
            catch (Exception ex)
            {
                return Result.Fail($"Error: {ex.Message}");
            }
        }
        public static Result DeleteFile(string serverRootPath, string filepath)
        {
            try
            {
                // Find the index of the very last forward slash
                int lastSlashIndex = filepath.LastIndexOf('/');

                if (lastSlashIndex != -1)
                {
                    // 1. Get everything before the last slash: "/uploads/employee"
                    string directoryPath = filepath.Substring(0, lastSlashIndex);

                    // 2. Get everything after the last slash: "test.jpg"
                    string fileName = filepath.Substring(lastSlashIndex + 1);

                    string serverPath = Path.Combine(serverRootPath, directoryPath.Substring(1, directoryPath.Length - 1));
                    serverPath = Path.Combine(serverPath, fileName);
                    if (File.Exists(serverPath))
                    {
                        File.Delete(serverPath);
                    }

                    return Result.Succeed();
                }

                return Result.Fail("Invalid filepath");
            }
            catch (Exception ex)
            {
                return Result.Fail($"Error: {ex.Message}");
            }
        }
        #endregion
    }
}
