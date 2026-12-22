using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ATOGRegistration.Payment.Services.Gateways
{
    /// <summary>
    /// BillDesk v1.2 message security. HMAC mode: the JSON is a JWS signed with HS256. Symmetric JOSE mode: the JSON is
    /// first encrypted as a JWE (alg "dir", enc "A128GCM") and the JWE is then signed. Headers carry the client id and,
    /// when BillDesk issued them, key ids (kid).
    /// </summary>
    internal static class BillDeskJose
    {
        public static string Protect(string json, string clientId, string signingKey, string? signingKeyId, string? encryptionKey, string? encryptionKeyId)
        {
            var payload = string.IsNullOrEmpty(encryptionKey) ? json : Encrypt(json, clientId, encryptionKey, encryptionKeyId);
            return Sign(payload, clientId, signingKey, signingKeyId);
        }

        /// <summary>Verifies the signature and, for an encrypted message, decrypts it. Null when the signature is wrong.</summary>
        public static string? Unprotect(string compact, string signingKey, string? encryptionKey)
        {
            var payload = Verify(compact.Trim(), signingKey);
            if (payload == null)
                return null;

            if (payload.Count(c => c == '.') == 4)
            {
                if (string.IsNullOrEmpty(encryptionKey))
                    throw new CryptographicException("BillDesk sent an encrypted message but no encryption key is configured.");
                payload = Decrypt(payload, encryptionKey);
            }
            return payload;
        }

        public static string Sign(string payload, string clientId, string key, string? keyId)
        {
            var header = new JsonObject { ["alg"] = "HS256", ["clientid"] = clientId };
            if (!string.IsNullOrEmpty(keyId))
                header["kid"] = keyId;

            var signingInput = Base64Url(Encoding.UTF8.GetBytes(header.ToJsonString())) + "." + Base64Url(Encoding.UTF8.GetBytes(payload));
            var signature = HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.ASCII.GetBytes(signingInput));
            return signingInput + "." + Base64Url(signature);
        }

        public static string? Verify(string compact, string key)
        {
            var parts = compact.Split('.');
            if (parts.Length != 3)
                return null;

            var header = JsonNode.Parse(FromBase64Url(parts[0]));
            if (header?["alg"]?.GetValue<string>() != "HS256")
                return null;

            var expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]));
            return CryptographicOperations.FixedTimeEquals(expected, FromBase64Url(parts[2]))
                ? Encoding.UTF8.GetString(FromBase64Url(parts[1]))
                : null;
        }

        public static string Encrypt(string plaintext, string clientId, string key, string? keyId)
        {
            var header = new JsonObject { ["alg"] = "dir", ["enc"] = "A128GCM", ["clientid"] = clientId };
            if (!string.IsNullOrEmpty(keyId))
                header["kid"] = keyId;
            var protectedHeader = Base64Url(Encoding.UTF8.GetBytes(header.ToJsonString()));

            var iv = RandomNumberGenerator.GetBytes(12);
            var input = Encoding.UTF8.GetBytes(plaintext);
            var cipher = new byte[input.Length];
            var tag = new byte[16];
            using (var aes = new AesGcm(AesKey(key), tag.Length))
                aes.Encrypt(iv, input, cipher, tag, Encoding.ASCII.GetBytes(protectedHeader));

            // Direct encryption: the encrypted-key part is empty
            return string.Join('.', protectedHeader, string.Empty, Base64Url(iv), Base64Url(cipher), Base64Url(tag));
        }

        public static string Decrypt(string compact, string key)
        {
            var parts = compact.Split('.');
            if (parts.Length != 5)
                throw new CryptographicException("Not an encrypted BillDesk message.");

            var header = JsonNode.Parse(FromBase64Url(parts[0]));
            if (header?["alg"]?.GetValue<string>() != "dir" || header?["enc"]?.GetValue<string>() != "A128GCM")
                throw new CryptographicException("Unsupported BillDesk encryption.");

            var cipher = FromBase64Url(parts[3]);
            var tag = FromBase64Url(parts[4]);
            var plain = new byte[cipher.Length];
            using (var aes = new AesGcm(AesKey(key), tag.Length))
                aes.Decrypt(FromBase64Url(parts[2]), cipher, tag, plain, Encoding.ASCII.GetBytes(parts[0]));
            return Encoding.UTF8.GetString(plain);
        }

        /// <summary>Reads the JSON payload without checking anything (only for logging a message that failed verification).</summary>
        public static JsonElement? PeekPayload(string compact)
        {
            try
            {
                var parts = compact.Split('.');
                return parts.Length == 3 ? JsonDocument.Parse(FromBase64Url(parts[1])).RootElement.Clone() : null;
            }
            catch (Exception ex) when (ex is FormatException or JsonException)
            {
                return null;
            }
        }

        private static byte[] AesKey(string key)
        {
            var bytes = Encoding.UTF8.GetBytes(key);
            return bytes.Length == 16
                ? bytes
                : throw new CryptographicException("The BillDesk encryption key must be 16 characters (A128GCM).");
        }

        private static string Base64Url(byte[] bytes) =>
            Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        private static byte[] FromBase64Url(string value)
        {
            var base64 = value.Replace('-', '+').Replace('_', '/');
            return Convert.FromBase64String(base64.PadRight(base64.Length + (4 - base64.Length % 4) % 4, '='));
        }
    }
}
