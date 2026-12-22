using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ATOGRegistration.Infrastructure.Services.Security
{
    /// <summary>
    /// Checks every upload before <see cref="FileStorageService"/> writes it (dynamic form files, workflow documents,
    /// base64 images). In order: file name, size, extension allow-list, real type from the file signature, then
    /// content checks per type, then the antivirus engine if one is configured. Refusals are logged with the file's
    /// SHA-256 so they can be traced.
    /// </summary>
    public class FileSecurityScanner : IFileSecurityScanner
    {
        public const string Pdf = "pdf", Png = "png", Jpeg = "jpeg", Gif = "gif", Bmp = "bmp", WebP = "webp", Ole = "ole", Zip = "zip";

        private static readonly Dictionary<string, string> ExpectedTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            [".pdf"] = Pdf,
            [".png"] = Png,
            [".jpg"] = Jpeg,
            [".jpeg"] = Jpeg,
            [".gif"] = Gif,
            [".bmp"] = Bmp,
            [".webp"] = WebP,
            [".doc"] = Ole,
            [".xls"] = Ole,
            [".docx"] = Zip,
            [".xlsx"] = Zip
        };

        /// <summary>Extensions that must never appear inside a name either (invoice.exe.pdf, photo.php.jpg).</summary>
        private static readonly HashSet<string> DangerousExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            "exe", "dll", "com", "bat", "cmd", "scr", "pif", "msi", "msp", "cpl", "lnk", "reg", "js", "jse", "vbs", "vbe",
            "wsf", "wsh", "ps1", "psm1", "hta", "jar", "sh", "php", "phtml", "php5", "asp", "aspx", "ashx", "asmx", "cshtml",
            "jsp", "html", "htm", "xhtml", "svg", "iso", "img", "vhd", "vhdx", "docm", "xlsm", "dotm", "xltm"
        };

        private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
        };

        /// <summary>Markup or server code hidden in an image or PDF (polyglot files).</summary>
        private static readonly string[] ScriptMarkers = { "<script", "<?php", "<%@", "<html", "<iframe", "<svg", "javascript:" };

        /// <summary>PDF names that run code, start programs or carry other files.</summary>
        private static readonly Regex PdfActiveContent = new(@"/(?:JavaScript|JS|Launch|EmbeddedFiles?|RichMedia|ImportData)(?![A-Za-z0-9])",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex PdfHexEscape = new("#([0-9A-Fa-f]{2})", RegexOptions.Compiled);
        private static readonly Regex OfficeRemoteReference = new(
            @"(attachedTemplate|subDocument|oleObject|frame)""[^>]*TargetMode=""External""|TargetMode=""External""[^>]*(attachedTemplate|subDocument|oleObject|frame)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex WordDde = new(@"\bDDE(AUTO)?\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Encoding Latin1 = Encoding.Latin1;

        private readonly FileSecurityOptions _options;
        private readonly IAntivirusScanner _antivirus;
        private readonly ILogger<FileSecurityScanner> _logger;

        public FileSecurityScanner(IOptions<FileSecurityOptions> options, IAntivirusScanner antivirus, ILogger<FileSecurityScanner> logger)
        {
            _options = options.Value;
            _antivirus = antivirus;
            _logger = logger;
        }

        public async Task<FileScanResultDto> ScanAsync(byte[] content, string fileName, CancellationToken cancellationToken = default)
        {
            content ??= Array.Empty<byte>();
            var sha256 = Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();
            var detected = DetectType(content);

            var reason = CheckName(fileName) ?? CheckSizeAndType(content, fileName, detected) ?? CheckContent(content, fileName, detected);

            string? antivirus = null;
            if (reason == null)
            {
                var verdict = await _antivirus.ScanAsync(content, cancellationToken);
                antivirus = verdict.Description;
                if (verdict.Infected)
                    reason = "The file was flagged by the virus scan.";
                else if (verdict.Failed && _options.ClamAv.FailClosed)
                    reason = "The file could not be checked for viruses right now. Please try again later.";
            }

            if (reason != null)
            {
                _logger.LogWarning("Upload refused: {Reason} File {FileName}, {Size} bytes, type {Type}, SHA-256 {Sha256}, antivirus {Antivirus}",
                    reason, SafeForLog(fileName), content.Length, detected ?? "unknown", sha256, antivirus ?? "-");
                return FileScanResultDto.Unsafe(reason, sha256, detected, antivirus);
            }
            return FileScanResultDto.Safe(sha256, detected, antivirus);
        }

        // ------------------------------------------------------------------ name, size, type

        private static string? CheckName(string? fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
                return "The file name is missing.";

            var name = Path.GetFileName(fileName.Replace('\\', '/'));
            if (name.Length == 0 || name.Length > 255)
                return "The file name is not valid.";
            if (name.Any(c => char.IsControl(c) || c is '<' or '>' or ':' or '"' or '|' or '?' or '*'))
                return "The file name contains characters that are not allowed.";
            // Right-to-left and other direction marks are used to disguise extensions (e.g. "cod.exe" shown as "exe.doc")
            if (name.Any(c => c is '‎' or '‏' or (>= '‪' and <= '‮') or (>= '⁦' and <= '⁩')))
                return "The file name contains characters that are not allowed.";
            if (name.EndsWith('.') || name.EndsWith(' '))
                return "The file name is not valid.";
            if (ReservedNames.Contains(Path.GetFileNameWithoutExtension(name).Split('.')[0]))
                return "The file name is not valid.";

            var parts = name.Split('.');
            if (parts.Skip(1).Take(parts.Length - 2).Any(p => DangerousExtensions.Contains(p.Trim())))
                return "The file name hides another file type.";
            return null;
        }

        private string? CheckSizeAndType(byte[] content, string fileName, string? detected)
        {
            if (content.Length == 0)
                return "The file is empty.";
            if (content.Length > _options.MaxFileBytes)
                return $"The file must be {_options.MaxFileBytes / 1024 / 1024} MB or smaller.";

            var extension = Path.GetExtension(fileName).ToLowerInvariant();
            if (string.IsNullOrEmpty(extension) || !_options.AllowedExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
                return $"File type {(string.IsNullOrEmpty(extension) ? "(none)" : extension)} is not allowed.";
            if (!ExpectedTypes.TryGetValue(extension, out var expected) || expected != detected)
                return $"The file content does not match its type ({extension}).";
            return null;
        }

        /// <summary>The real type from the first bytes (null when not one we accept).</summary>
        public static string? DetectType(byte[] content)
        {
            ReadOnlySpan<byte> data = content;
            if (data.StartsWith("%PDF-"u8) || data[..Math.Min(1024, data.Length)].IndexOf("%PDF-"u8) >= 0)
                return Pdf;
            if (data.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
                return Png;
            if (data.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF }))
                return Jpeg;
            if (data.StartsWith("GIF87a"u8) || data.StartsWith("GIF89a"u8))
                return Gif;
            if (data.Length >= 26 && data.StartsWith("BM"u8))
                return Bmp;
            if (data.Length >= 16 && data.StartsWith("RIFF"u8) && data.Slice(8, 4).SequenceEqual("WEBP"u8))
                return WebP;
            if (data.StartsWith(new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 }))
                return Ole;
            if (data.StartsWith(new byte[] { 0x50, 0x4B, 0x03, 0x04 }))
                return Zip;
            return null;
        }

        // ------------------------------------------------------------------ content

        private string? CheckContent(byte[] content, string fileName, string? detected) => detected switch
        {
            Pdf => CheckPdf(content),
            Png or Jpeg or Gif or Bmp or WebP => CheckImage(content, detected),
            Zip => CheckOfficeOpenXml(content, Path.GetExtension(fileName).ToLowerInvariant()),
            Ole => CheckOfficeBinary(content),
            _ => null
        };

        private string? CheckPdf(byte[] content)
        {
            if (((ReadOnlySpan<byte>)content).LastIndexOf("%%EOF"u8) < 0)
                return "The PDF is damaged or incomplete.";
            if (HasScriptMarker(content))
                return "The PDF contains hidden script or web content.";
            if (!_options.BlockPdfActiveContent)
                return null;

            if (HasPdfActiveContent(Latin1.GetString(content)))
                return "The PDF contains scripts, launch actions or embedded files, which are not allowed.";

            // Objects can also hide inside compressed streams (e.g. object streams)
            long budget = _options.MaxUncompressedBytes;
            foreach (var stream in FlateStreams(content))
            {
                var expanded = Inflate(stream, ref budget);
                if (expanded == null)
                    continue;
                if (budget < 0)
                    return "The PDF expands to an unsafe size.";
                if (HasPdfActiveContent(Latin1.GetString(expanded)))
                    return "The PDF contains scripts, launch actions or embedded files, which are not allowed.";
            }
            return null;
        }

        private static bool HasPdfActiveContent(string text) =>
            PdfActiveContent.IsMatch(text)
            || (text.Contains('#') && PdfActiveContent.IsMatch(PdfHexEscape.Replace(text, m => ((char)Convert.ToByte(m.Groups[1].Value, 16)).ToString())));

        /// <summary>Raw data of the PDF's FlateDecode streams.</summary>
        private static IEnumerable<byte[]> FlateStreams(byte[] content)
        {
            var position = 0;
            while (position < content.Length)
            {
                var start = ((ReadOnlySpan<byte>)content)[position..].IndexOf("stream"u8);
                if (start < 0)
                    yield break;
                start += position;
                var dataStart = start + 6;
                if (dataStart < content.Length && content[dataStart] == '\r')
                    dataStart++;
                if (dataStart < content.Length && content[dataStart] == '\n')
                    dataStart++;

                var end = dataStart >= content.Length ? -1 : ((ReadOnlySpan<byte>)content)[dataStart..].IndexOf("endstream"u8);
                if (end < 0)
                    yield break;
                end += dataStart;

                // "endstream" itself also contains "stream": only real stream starts have a dictionary before them
                var isEndKeyword = start >= 3 && content[start - 3] == 'e' && content[start - 2] == 'n' && content[start - 1] == 'd';
                var dictionaryFrom = Math.Max(0, start - 512);
                if (!isEndKeyword && ((ReadOnlySpan<byte>)content)[dictionaryFrom..start].IndexOf("FlateDecode"u8) >= 0)
                    yield return content[dataStart..end];

                position = end + 9;
            }
        }

        /// <summary>Inflates a zlib stream within the remaining budget (budget below 0: too large); null when not zlib.</summary>
        private static byte[]? Inflate(byte[] data, ref long budget)
        {
            try
            {
                using var input = new ZLibStream(new MemoryStream(data), CompressionMode.Decompress);
                using var output = new MemoryStream();
                var buffer = new byte[81920];
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    budget -= read;
                    if (budget < 0)
                        return Array.Empty<byte>();
                    output.Write(buffer, 0, read);
                }
                return output.ToArray();
            }
            catch (InvalidDataException)
            {
                return null;
            }
        }

        private string? CheckImage(byte[] content, string type)
        {
            ReadOnlySpan<byte> data = content;
            long width = 0, height = 0;
            int end;

            if (type == Png)
            {
                if (data.Length < 33 || !data.Slice(12, 4).SequenceEqual("IHDR"u8))
                    return "The image is damaged.";
                width = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(16, 4));
                height = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(20, 4));
                var iend = data.LastIndexOf("IEND"u8);
                if (iend < 0)
                    return "The image is damaged or incomplete.";
                end = iend + 8; // chunk type + CRC
            }
            else if (type == Jpeg)
            {
                (width, height) = JpegSize(data);
                var eoi = data.LastIndexOf(new byte[] { 0xFF, 0xD9 });
                if (eoi < 0)
                    return "The image is damaged or incomplete.";
                end = eoi + 2;
            }
            else if (type == Bmp)
            {
                // The header states the file size; anything after it is appended data
                end = (int)Math.Min(int.MaxValue, BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(2, 4)));
                if (end < 26 || end > data.Length)
                    return "The image is damaged or incomplete.";
                width = Math.Abs((long)BinaryPrimitives.ReadInt32LittleEndian(data.Slice(18, 4)));
                height = Math.Abs((long)BinaryPrimitives.ReadInt32LittleEndian(data.Slice(22, 4)));
            }
            else if (type == WebP)
            {
                // RIFF size + 8 is the whole file
                var riff = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(4, 4));
                end = (int)Math.Min(int.MaxValue, riff + 8L);
                if (end > data.Length)
                    return "The image is damaged or incomplete.";
                (width, height) = WebPSize(data);
            }
            else
            {
                if (data.Length < 10)
                    return "The image is damaged.";
                width = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(6, 2));
                height = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(8, 2));
                end = data.LastIndexOf((byte)0x3B) + 1;
                if (end <= 0)
                    return "The image is damaged or incomplete.";
            }

            if (width * height > _options.MaxImagePixels)
                return "The image is too large.";
            // Data after the end of the image is how files are smuggled inside pictures
            if (content.Length - end > 16)
                return "The image contains extra data after the picture.";
            if (HasScriptMarker(content))
                return "The image contains hidden script or web content.";
            return null;
        }

        /// <summary>Canvas size of a WebP (VP8X, VP8 or VP8L chunk); 0 when not readable.</summary>
        private static (long Width, long Height) WebPSize(ReadOnlySpan<byte> data)
        {
            if (data.Length < 30)
                return (0, 0);
            var chunk = data.Slice(12, 4);
            if (chunk.SequenceEqual("VP8X"u8))
                return (1 + (data[24] | data[25] << 8 | data[26] << 16), 1 + (data[27] | data[28] << 8 | data[29] << 16));
            if (chunk.SequenceEqual("VP8 "u8))
                return (BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(26, 2)) & 0x3FFF, BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(28, 2)) & 0x3FFF);
            if (chunk.SequenceEqual("VP8L"u8))
            {
                var bits = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(21, 4));
                return (1 + (bits & 0x3FFF), 1 + ((bits >> 14) & 0x3FFF));
            }
            return (0, 0);
        }

        private static (long Width, long Height) JpegSize(ReadOnlySpan<byte> data)
        {
            var i = 2;
            while (i + 9 < data.Length && data[i] == 0xFF)
            {
                var marker = data[i + 1];
                if (marker is 0xD8 or 0x01 or (>= 0xD0 and <= 0xD7) or 0xFF)
                {
                    i += marker == 0xFF ? 1 : 2;
                    continue;
                }
                var length = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(i + 2, 2));
                if (marker is >= 0xC0 and <= 0xC3)
                    return (BinaryPrimitives.ReadUInt16BigEndian(data.Slice(i + 7, 2)), BinaryPrimitives.ReadUInt16BigEndian(data.Slice(i + 5, 2)));
                if (marker == 0xDA || length < 2)
                    break;
                i += 2 + length;
            }
            return (0, 0);
        }

        private string? CheckOfficeOpenXml(byte[] content, string extension)
        {
            try
            {
                using var archive = new ZipArchive(new MemoryStream(content), ZipArchiveMode.Read);
                if (archive.Entries.Count > _options.MaxArchiveEntries)
                    return "The document contains too many parts.";

                long declared = archive.Entries.Sum(e => e.Length);
                if (declared > _options.MaxUncompressedBytes || declared > content.Length * _options.MaxCompressionRatio)
                    return "The document expands to an unsafe size.";

                var names = archive.Entries.Select(e => e.FullName.Replace('\\', '/')).ToList();
                if (names.Any(n => n.StartsWith('/') || n.Contains("..") || n.Contains(':')))
                    return "The document contains unsafe paths.";
                if (!names.Contains("[Content_Types].xml"))
                    return $"The file content does not match its type ({extension}).";
                var root = extension == ".docx" ? "word/" : "xl/";
                if (!names.Any(n => n.StartsWith(root, StringComparison.OrdinalIgnoreCase)))
                    return $"The file content does not match its type ({extension}).";

                if (!_options.BlockOfficeActiveContent)
                    return null;

                if (names.Any(n => n.EndsWith("vbaProject.bin", StringComparison.OrdinalIgnoreCase) || n.EndsWith("vbaData.xml", StringComparison.OrdinalIgnoreCase)))
                    return "The document contains macros, which are not allowed.";
                if (names.Any(n => n.Contains("/activeX/", StringComparison.OrdinalIgnoreCase)))
                    return "The document contains ActiveX controls, which are not allowed.";
                if (names.Any(n => n.StartsWith("xl/externalLinks/", StringComparison.OrdinalIgnoreCase)))
                    return "The document links to other files, which is not allowed.";
                if (names.Any(n => n.Contains("/embeddings/", StringComparison.OrdinalIgnoreCase)
                    && DangerousExtensions.Contains(Path.GetExtension(n).TrimStart('.'))))
                    return "The document contains embedded programs, which are not allowed.";

                long budget = _options.MaxUncompressedBytes;
                foreach (var entry in archive.Entries)
                {
                    var name = entry.FullName.Replace('\\', '/');
                    var inspect = name == "[Content_Types].xml"
                        || name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase)
                        || (name.StartsWith("word/", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                        || name.Contains("/embeddings/", StringComparison.OrdinalIgnoreCase);
                    if (!inspect)
                        continue;

                    var data = ReadEntry(entry, ref budget);
                    if (budget < 0)
                        return "The document expands to an unsafe size.";

                    if (name.Contains("/embeddings/", StringComparison.OrdinalIgnoreCase))
                    {
                        if (HasUtf16(data, "\u0001Ole10Native"))
                            return "The document contains embedded programs, which are not allowed.";
                        continue;
                    }

                    var text = Encoding.UTF8.GetString(data);
                    if (name == "[Content_Types].xml" && text.Contains("macroEnabled", StringComparison.OrdinalIgnoreCase))
                        return "The document contains macros, which are not allowed.";
                    if (name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase) && OfficeRemoteReference.IsMatch(text))
                        return "The document loads content from outside, which is not allowed.";
                    if (name.StartsWith("word/", StringComparison.OrdinalIgnoreCase) && text.Contains("instrText", StringComparison.Ordinal)
                        && Regex.Matches(text, @"<w:instrText[^>]*>([^<]*)</w:instrText>").Any(m => WordDde.IsMatch(m.Groups[1].Value)))
                        return "The document contains DDE fields, which are not allowed.";
                }
                return null;
            }
            catch (InvalidDataException)
            {
                return "The document is damaged.";
            }
        }

        private static byte[] ReadEntry(ZipArchiveEntry entry, ref long budget)
        {
            using var input = entry.Open();
            using var output = new MemoryStream();
            var buffer = new byte[81920];
            int read;
            while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                budget -= read;
                if (budget < 0)
                    break;
                output.Write(buffer, 0, read);
            }
            return output.ToArray();
        }

        private string? CheckOfficeBinary(byte[] content)
        {
            if (!_options.BlockOfficeActiveContent)
                return null;
            // Stream names in the compound file directory are UTF-16
            if (HasUtf16(content, "_VBA_PROJECT"))
                return "The document contains macros, which are not allowed.";
            if (HasUtf16(content, "\u0001Ole10Native"))
                return "The document contains embedded programs, which are not allowed.";
            return null;
        }

        // ------------------------------------------------------------------ helpers

        private static bool HasScriptMarker(byte[] content)
        {
            var lowered = new byte[content.Length];
            for (var i = 0; i < content.Length; i++)
            {
                var b = content[i];
                lowered[i] = b is >= (byte)'A' and <= (byte)'Z' ? (byte)(b + 32) : b;
            }
            foreach (var marker in ScriptMarkers)
            {
                if (((ReadOnlySpan<byte>)lowered).IndexOf(Encoding.ASCII.GetBytes(marker)) >= 0)
                    return true;
            }
            return false;
        }

        private static bool HasUtf16(byte[] content, string text) =>
            ((ReadOnlySpan<byte>)content).IndexOf(Encoding.Unicode.GetBytes(text)) >= 0;

        private static string SafeForLog(string? value) =>
            string.IsNullOrEmpty(value) ? "(none)" : new string(value.Take(255).Select(c => char.IsControl(c) ? '?' : c).ToArray());
    }
}
