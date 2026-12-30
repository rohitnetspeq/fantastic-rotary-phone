using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;

namespace ATOGRegistration.Infrastructure.Services.Security
{
    /// <summary>Result of an antivirus scan. <see cref="Scanned"/> is false when no engine is configured.</summary>
    public record AntivirusVerdict(bool Scanned, bool Infected, bool Failed, string? Description)
    {
        public static AntivirusVerdict NotConfigured { get; } = new(false, false, false, null);
    }

    /// <summary>An antivirus engine the upload scanner can call (ClamAV by default; replace for another engine).</summary>
    public interface IAntivirusScanner
    {
        Task<AntivirusVerdict> ScanAsync(byte[] content, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Streams the file to a clamd daemon (zINSTREAM over TCP) when FileSecurity:ClamAv:Enabled is true.
    /// clamd answers "stream: OK" or "stream: &lt;signature&gt; FOUND".
    /// </summary>
    public class ClamAvScanner : IAntivirusScanner
    {
        private const int ChunkSize = 64 * 1024;

        private readonly ClamAvOptions _options;
        private readonly ILogger<ClamAvScanner> _logger;

        public ClamAvScanner(IOptions<FileSecurityOptions> options, ILogger<ClamAvScanner> logger)
        {
            _options = options.Value.ClamAv;
            _logger = logger;
        }

        public async Task<AntivirusVerdict> ScanAsync(byte[] content, CancellationToken cancellationToken = default)
        {
            if (!_options.Enabled)
                return AntivirusVerdict.NotConfigured;

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, _options.TimeoutSeconds)));
            try
            {
                using var client = new TcpClient();
                await client.ConnectAsync(_options.Host, _options.Port, timeout.Token);
                await using var stream = client.GetStream();

                await stream.WriteAsync("zINSTREAM\0"u8.ToArray(), timeout.Token);
                var size = new byte[4];
                for (var offset = 0; offset < content.Length; offset += ChunkSize)
                {
                    var length = Math.Min(ChunkSize, content.Length - offset);
                    BinaryPrimitives.WriteInt32BigEndian(size, length);
                    await stream.WriteAsync(size, timeout.Token);
                    await stream.WriteAsync(content.AsMemory(offset, length), timeout.Token);
                }
                BinaryPrimitives.WriteInt32BigEndian(size, 0);
                await stream.WriteAsync(size, timeout.Token);
                await stream.FlushAsync(timeout.Token);

                var reply = await ReadReplyAsync(stream, timeout.Token);
                if (reply.EndsWith("OK", StringComparison.Ordinal))
                    return new AntivirusVerdict(true, false, false, "ClamAV: OK");
                if (reply.EndsWith("FOUND", StringComparison.Ordinal))
                    return new AntivirusVerdict(true, true, false, "ClamAV: " + reply);

                _logger.LogWarning("ClamAV returned an unexpected reply: {Reply}", reply);
                return new AntivirusVerdict(true, false, true, "ClamAV: " + reply);
            }
            catch (Exception ex) when (ex is SocketException or IOException or OperationCanceledException)
            {
                if (cancellationToken.IsCancellationRequested)
                    throw;
                _logger.LogWarning(ex, "ClamAV at {Host}:{Port} could not scan the upload", _options.Host, _options.Port);
                return new AntivirusVerdict(false, false, true, "ClamAV unavailable");
            }
        }

        private static async Task<string> ReadReplyAsync(NetworkStream stream, CancellationToken cancellationToken)
        {
            var buffer = new byte[1024];
            var reply = new StringBuilder();
            int read;
            while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
            {
                reply.Append(Encoding.ASCII.GetString(buffer, 0, read));
                if (reply.ToString().Contains('\0'))
                    break;
            }
            return reply.ToString().TrimEnd('\0', '\n', '\r', ' ');
        }
    }
}
