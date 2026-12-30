using System.Security.Cryptography;
using System.Text;

namespace ATOGRegistration.Csc.Services
{
    /// <summary>
    /// The message format of CSC's wallet and Bridge APIs, as CSC's BridgePG.dll (Crypto.encrypt / decrypt) builds it,
    /// without that library's shared static state and its console output of key material:
    /// <list type="number">
    /// <item>text + "checksum=" + base64(RSA-SHA256 PKCS#1 v1.5 signature of the text, by the merchant's private key);</item>
    /// <item>that, ASCII, encrypted with AES-256-CBC / PKCS7 (CSC's fixed key "1234…32" and IV "0000…16");</item>
    /// <item>the AES key RSA-OAEP (SHA-1) encrypted with CSC's public key (a 1024-bit key: 128 bytes) in front;</item>
    /// <item>base64 of key block + cipher text.</item>
    /// </list>
    /// Answers are read the other way round and accepted only when CSC's signature checks out.
    /// </summary>
    public sealed class CscBridgeCrypto
    {
        private const string Checksum = "checksum=";
        private const int KeyBlockLength = 128;
        private static readonly byte[] AesKey = Encoding.ASCII.GetBytes("12345678901234567890123456789012");
        private static readonly byte[] AesIv = Encoding.ASCII.GetBytes("0000000000000000");

        private readonly string _cscPublicKeyPem;
        private readonly string _merchantPrivateKeyPem;

        /// <param name="cscPublicKey">CSC's public key (PEM, or base64 of the PEM as CSC hands it out).</param>
        /// <param name="merchantPrivateKey">The merchant's private key (PKCS#8 PEM, or base64 of it).</param>
        public CscBridgeCrypto(string cscPublicKey, string merchantPrivateKey)
        {
            _cscPublicKeyPem = Pem(cscPublicKey);
            _merchantPrivateKeyPem = Pem(merchantPrivateKey);
        }

        public string Encrypt(string message)
        {
            using var merchant = RSA.Create();
            merchant.ImportFromPem(_merchantPrivateKeyPem);
            var signature = merchant.SignData(Encoding.ASCII.GetBytes(message), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var signed = Encoding.ASCII.GetBytes(message + Checksum + Convert.ToBase64String(signature));

            using var csc = RSA.Create();
            csc.ImportFromPem(_cscPublicKeyPem);
            var keyBlock = csc.Encrypt(AesKey, RSAEncryptionPadding.OaepSHA1);
            if (keyBlock.Length != KeyBlockLength)
                throw new CryptographicException($"CSC's public key must be a 1024-bit RSA key (its block is {keyBlock.Length} bytes).");

            using var aes = Aes.Create();
            aes.Key = AesKey;
            var cipher = aes.EncryptCbc(signed, AesIv, PaddingMode.PKCS7);

            var result = new byte[keyBlock.Length + cipher.Length];
            Buffer.BlockCopy(keyBlock, 0, result, 0, keyBlock.Length);
            Buffer.BlockCopy(cipher, 0, result, keyBlock.Length, cipher.Length);
            return Convert.ToBase64String(result);
        }

        /// <summary>The text of a message from CSC; null when it cannot be read or its signature does not check out.</summary>
        public string? Decrypt(string message)
        {
            try
            {
                var bytes = Convert.FromBase64String(message.Trim());
                if (bytes.Length <= KeyBlockLength)
                    return null;

                using var merchant = RSA.Create();
                merchant.ImportFromPem(_merchantPrivateKeyPem);
                var key = merchant.Decrypt(bytes.AsSpan(0, KeyBlockLength).ToArray(), RSAEncryptionPadding.OaepSHA1);

                using var aes = Aes.Create();
                aes.Key = key;
                var plain = Encoding.ASCII.GetString(aes.DecryptCbc(bytes.AsSpan(KeyBlockLength), AesIv, PaddingMode.PKCS7));

                var at = plain.LastIndexOf(Checksum, StringComparison.Ordinal);
                if (at < 0)
                    return null;
                var text = plain[..at];
                var signature = Convert.FromBase64String(plain[(at + Checksum.Length)..]);

                using var csc = RSA.Create();
                csc.ImportFromPem(_cscPublicKeyPem);
                return csc.VerifyData(Encoding.ASCII.GetBytes(text), signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1) ? text : null;
            }
            catch (Exception ex) when (ex is CryptographicException or FormatException or ArgumentException)
            {
                return null;
            }
        }

        /// <summary>"a=1|b=2|" as fields (values may be empty; the first '=' splits).</summary>
        public static Dictionary<string, string> Fields(string text)
        {
            var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in text.Split('|', StringSplitOptions.RemoveEmptyEntries))
            {
                var at = part.IndexOf('=');
                if (at > 0)
                    fields[part[..at].Trim()] = part[(at + 1)..];
            }
            return fields;
        }

        /// <summary>"a=1|b=2|", in the order given (CSC reads the fields by name).</summary>
        public static string Message(IEnumerable<KeyValuePair<string, string?>> fields) =>
            string.Concat(fields.Select(f => f.Key + "=" + (f.Value ?? string.Empty) + "|"));

        /// <summary>A PEM as given, or decoded from base64 (CSC hands keys out base64-encoded).</summary>
        private static string Pem(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
                throw new ArgumentException("A CSC key is missing (Csc:CscPublicKey / Csc:MerchantPrivateKey).");
            key = key.Trim();
            return key.Contains("-----BEGIN", StringComparison.Ordinal) ? key : Encoding.UTF8.GetString(Convert.FromBase64String(key));
        }
    }
}
