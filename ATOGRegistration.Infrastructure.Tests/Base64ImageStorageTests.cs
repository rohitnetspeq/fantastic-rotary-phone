using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ATOGRegistration.Infrastructure.Services;
using ATOGRegistration.Infrastructure.Services.Security;
using ATOGRegistration.Shared.Exceptions;
using System.Text;

namespace ATOGRegistration.Infrastructure.Tests
{
    /// <summary>
    /// Base64 images in form schemas and submissions are saved as files in sub-folders of the uploads root
    /// (forms/schema-images, forms/submissions/{id}, forms/drafts/{id}) — never kept as base64 in the database.
    /// </summary>
    public class Base64ImageStorageTests : IDisposable
    {
        private sealed class TestEnvironment : IHostEnvironment
        {
            public string EnvironmentName { get; set; } = "Test";
            public string ApplicationName { get; set; } = "Test";
            public string ContentRootPath { get; set; } = string.Empty;
            public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        }

        private sealed class NoAntivirus : IAntivirusScanner
        {
            public Task<AntivirusVerdict> ScanAsync(byte[] content, CancellationToken cancellationToken = default) =>
                Task.FromResult(AntivirusVerdict.NotConfigured);
        }

        private readonly string _root = Path.Combine(Path.GetTempPath(), "sdmis-b64-" + Guid.NewGuid().ToString("N"));
        private readonly FileStorageService _storage;
        private readonly JsonBase64ImageProcessor _processor;

        public Base64ImageStorageTests()
        {
            var scanner = new FileSecurityScanner(Options.Create(new FileSecurityOptions()), new NoAntivirus(), NullLogger<FileSecurityScanner>.Instance);
            _storage = new FileStorageService(new TestEnvironment { ContentRootPath = _root }, NullLogger<FileStorageService>.Instance, scanner);
            _processor = new JsonBase64ImageProcessor(_storage, NullLogger<JsonBase64ImageProcessor>.Instance);
        }

        public void Dispose()
        {
            if (Directory.Exists(_root))
                Directory.Delete(_root, true);
        }

        // ------------------------------------------------------------------ samples

        private static byte[] Concat(params byte[][] parts) => parts.SelectMany(p => p).ToArray();
        private static byte[] Ascii(string text) => Encoding.Latin1.GetBytes(text);
        private static byte[] Le32(int value) => BitConverter.GetBytes(value);

        private static byte[] Png(byte[]? afterEnd = null) => Concat(
            new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A },
            new byte[] { 0, 0, 0, 13 }, Ascii("IHDR"), new byte[] { 0, 0, 0, 1, 0, 0, 0, 1, 8, 2, 0, 0, 0 }, new byte[4],
            new byte[4], Ascii("IEND"), new byte[4],
            afterEnd ?? Array.Empty<byte>());

        /// <summary>A 2×2 24-bit BMP; <paramref name="extra"/> is appended after the size the header states.</summary>
        private static byte[] Bmp(byte[]? extra = null, int width = 2, int height = 2)
        {
            var pixels = new byte[16];
            var size = 14 + 40 + pixels.Length;
            var header = Concat(Ascii("BM"), Le32(size), new byte[4], Le32(54));
            var info = Concat(Le32(40), Le32(width), Le32(height), new byte[] { 1, 0, 24, 0 }, new byte[24]);
            return Concat(header, info, pixels, extra ?? Array.Empty<byte>());
        }

        /// <summary>A lossless (VP8L) WebP header of the given size.</summary>
        private static byte[] WebP(int width = 4, int height = 4, byte[]? extra = null)
        {
            var bits = (uint)((width - 1) & 0x3FFF) | (uint)(((height - 1) & 0x3FFF) << 14);
            var vp8l = Concat(new byte[] { 0x2F }, BitConverter.GetBytes(bits), new byte[8]);
            var chunk = Concat(Ascii("VP8L"), Le32(vp8l.Length), vp8l);
            var body = Concat(Ascii("WEBP"), chunk);
            return Concat(Ascii("RIFF"), Le32(body.Length), body, extra ?? Array.Empty<byte>());
        }

        private static string DataUri(string type, byte[] bytes) => $"data:image/{type};base64,{Convert.ToBase64String(bytes)}";

        private string Physical(string url) => _storage.GetPhysicalPath(url);

        // ------------------------------------------------------------------ tests

        [Theory]
        [InlineData("forms/schema-images")]
        [InlineData("forms/submissions/7f2c1d3e-1111-4a5b-9c9d-0123456789ab")]
        [InlineData("forms/drafts/7f2c1d3e-1111-4a5b-9c9d-0123456789ab")]
        public async Task Images_in_form_json_are_saved_as_files_in_sub_folders(string folder)
        {
            var json = $$"""{ "photo": "{{DataUri("png", Png())}}", "name": "Asha" }""";

            var processed = await _processor.ProcessJsonAsync(json, folder);

            Assert.DoesNotContain("base64,", processed);
            Assert.Contains($"/Files/Serve?path={Uri.EscapeDataString("/uploads/" + folder + "/")}", processed);
            var url = Uri.UnescapeDataString(processed.Split("path=")[1].Split('"')[0]);
            Assert.True(File.Exists(Physical(url)));
            Assert.Contains(Path.Combine("wwwroot", "uploads", Path.Combine(folder.Split('/'))), Physical(url));
        }

        [Fact]
        public async Task Bmp_and_webp_images_are_accepted()
        {
            var json = $$"""{ "a": "{{DataUri("bmp", Bmp())}}", "b": "{{DataUri("webp", WebP())}}" }""";

            var processed = await _processor.ProcessJsonAsync(json, "forms/schema-images");

            Assert.DoesNotContain("base64,", processed);
            Assert.Contains(".bmp", processed);
            Assert.Contains(".webp", processed);
        }

        [Fact]
        public async Task A_refused_image_stops_the_save_with_a_clear_message()
        {
            var json = $$"""{ "photo": "{{DataUri("png", Png(afterEnd: Ascii("PK\u0003\u0004 smuggled archive data....")))}}" }""";

            var error = await Assert.ThrowsAsync<UploadRejectedException>(() => _processor.ProcessJsonAsync(json, "forms/submissions/abc"));
            Assert.Contains("A file in the form could not be accepted", error.Message);
            Assert.Contains("extra data", error.Message);
        }

        /// <summary>A PDF whose base64 has a '+' (the '~' fall on every byte position).</summary>
        private static byte[] PdfWithPlus() => Ascii("%PDF-1.4\n1 0 obj << /Type /Catalog >> endobj\n% ~~~\ntrailer << /Root 1 0 R >>\n%%EOF\n");

        /// <summary>The answers as the submission services write them: bound to a dictionary, then serialized.</summary>
        private static string AsSubmitted(string json) =>
            System.Text.Json.JsonSerializer.Serialize(System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object>>(json));

        [Fact]
        public async Task Files_in_serialized_answers_are_saved_although_plus_is_written_as_u002B()
        {
            var base64 = Convert.ToBase64String(PdfWithPlus());
            Assert.Contains("+", base64);
            var json = AsSubmitted($$"""{ "docs": [ { "name": "deed.pdf", "type": "application/pdf", "content": "data:application/pdf;base64,{{base64}}" } ], "name": "Asha" }""");
            Assert.Contains("\\u002B", json);

            var processed = await _processor.ProcessJsonAsync(json, "forms/submissions/abc");

            Assert.DoesNotContain("base64", processed);
            var content = System.Text.Json.Nodes.JsonNode.Parse(processed)!["docs"]![0]!["content"]!.GetValue<string>();
            var url = Uri.UnescapeDataString(content.Split("path=")[1]);
            Assert.EndsWith(".pdf", url);
            Assert.Equal(PdfWithPlus(), File.ReadAllBytes(Physical(url)));
            Assert.Equal("Asha", System.Text.Json.Nodes.JsonNode.Parse(processed)!["name"]!.GetValue<string>());
        }

        [Fact]
        public async Task The_file_name_gives_the_type_when_the_mime_type_does_not()
        {
            var json = $$"""{ "f": [ { "name": "deed.pdf", "type": "", "content": "data:application/octet-stream;base64,{{Convert.ToBase64String(PdfWithPlus())}}" } ] }""";

            var processed = await _processor.ProcessJsonAsync(json, "forms/drafts/abc");

            Assert.DoesNotContain("base64", processed);
            Assert.Contains(".pdf", processed);
        }

        [Fact]
        public async Task A_damaged_file_stops_the_save_instead_of_being_kept_as_base64()
        {
            var json = """{ "photo": "data:image/png;base64,iVBORw0KGgo=AAA" }""";

            var error = await Assert.ThrowsAsync<UploadRejectedException>(() => _processor.ProcessJsonAsync(json, "forms/submissions/abc"));
            Assert.Contains("damaged", error.Message);
        }

        [Fact]
        public async Task Json_without_files_is_returned_unchanged()
        {
            var json = """{ "note": "data: none here", "n": 1 }""";

            Assert.Same(json, await _processor.ProcessJsonAsync(json, "forms/submissions/abc"));
        }

        [Theory]
        [InlineData("../secrets")]
        [InlineData("forms/../../web.config")]
        [InlineData("forms/sub folder")]
        [InlineData("other/schema-images")]
        [InlineData("forms/a/b/c/d")]
        public async Task Unsafe_folders_are_refused(string folder)
        {
            var bytes = Png();
            await Assert.ThrowsAsync<UploadRejectedException>(() =>
                _storage.SaveBase64FileAsync(Convert.ToBase64String(bytes), "image.png", folder));
        }

        [Fact]
        public async Task Bmp_and_webp_with_appended_data_or_bomb_sizes_are_refused()
        {
            var scanner = new FileSecurityScanner(Options.Create(new FileSecurityOptions()), new NoAntivirus(), NullLogger<FileSecurityScanner>.Instance);

            Assert.True((await scanner.ScanAsync(Bmp(), "a.bmp")).IsSafe);
            Assert.True((await scanner.ScanAsync(WebP(), "a.webp")).IsSafe);
            Assert.Contains("extra data", (await scanner.ScanAsync(Bmp(new byte[100]), "a.bmp")).Reason);
            Assert.Contains("extra data", (await scanner.ScanAsync(WebP(extra: new byte[100]), "a.webp")).Reason);
            Assert.Contains("too large", (await scanner.ScanAsync(Bmp(width: 100_000, height: 100_000), "a.bmp")).Reason);
            Assert.Contains("too large", (await scanner.ScanAsync(WebP(16_000, 16_000), "a.webp")).Reason);
            Assert.Contains("does not match", (await scanner.ScanAsync(Bmp(), "a.webp")).Reason);
        }
    }
}
