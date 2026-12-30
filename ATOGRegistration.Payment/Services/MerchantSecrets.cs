using Microsoft.AspNetCore.DataProtection;
using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Entities;
using System.Security.Cryptography;

namespace ATOGRegistration.Payment.Services
{
    /// <summary>
    /// Encrypts merchant secrets at rest with ASP.NET Core Data Protection. The key ring must be persisted and shared by
    /// every API instance (PersistKeysToFileSystem / database), otherwise stored secrets cannot be read after a restart.
    /// </summary>
    public class MerchantSecrets
    {
        private readonly IDataProtector _protector;

        public MerchantSecrets(IDataProtectionProvider provider)
        {
            // The purpose is part of the key: keep it as is, or stored secrets can no longer be read
            _protector = provider.CreateProtector("SDMIS.Payment.MerchantSecrets.v1");
        }

        public string Protect(string secret) => _protector.Protect(secret);

        public GatewayAccount Open(utblPayMerchant merchant)
        {
            try
            {
                return new GatewayAccount
                {
                    Merchant = merchant,
                    // A configured API may have no secret at all (e.g. a bank API without a salt)
                    Secret = string.IsNullOrEmpty(merchant.SecretProtected) ? string.Empty : _protector.Unprotect(merchant.SecretProtected),
                    WebhookSecret = string.IsNullOrEmpty(merchant.WebhookSecretProtected) ? null : _protector.Unprotect(merchant.WebhookSecretProtected),
                    EncryptionKey = string.IsNullOrEmpty(merchant.EncryptionKeyProtected) ? null : _protector.Unprotect(merchant.EncryptionKeyProtected)
                };
            }
            catch (CryptographicException ex)
            {
                throw new PaymentException(PaymentErrorCode.InvalidState,
                    $"The gateway keys of '{merchant.ServiceCode}' cannot be read on this server (Data Protection key ring changed). Enter them again.", ex);
            }
        }
    }
}
