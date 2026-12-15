using System.Security.Cryptography;
using System.Text;
using Application.Interfaces.Statutory;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;

namespace Application.Services.Statutory
{
    /// <summary>
    /// Encryption at rest via ASP.NET Data Protection (the same key ring the API already persists under App_Data/Keys - keep it backed up:
    /// without it the stored ciphertext cannot be read). Uniqueness uses an HMAC-SHA256 so identical identifiers can be detected without
    /// decrypting. Set StatutoryData:HashKey in configuration (any long random string) for production; changing it later invalidates the
    /// stored hashes, so set it once before real data is entered.
    /// </summary>
    public class StatutoryDataProtector : IStatutoryDataProtector
    {
        private const string Purpose = "HRMS.EmployeeStatutory.v1";
        private const string FallbackHashKey = "HRMS-STATUTORY-DEFAULT-HASH-KEY-CHANGE-IN-CONFIG";

        private readonly IDataProtector _protector;
        private readonly byte[] _hashKey;

        public StatutoryDataProtector(IDataProtectionProvider provider, IConfiguration configuration)
        {
            _protector = provider.CreateProtector(Purpose);
            var key = configuration["StatutoryData:HashKey"];
            _hashKey = Encoding.UTF8.GetBytes(string.IsNullOrWhiteSpace(key) ? FallbackHashKey : key);
        }

        public string Protect(string plain) => _protector.Protect(plain);

        public string? Unprotect(string? cipher)
        {
            if (string.IsNullOrEmpty(cipher)) return null;
            try { return _protector.Unprotect(cipher); }
            catch (CryptographicException) { return null; }   // key ring changed/lost: treat as unreadable, never crash a page
        }

        public string Hash(string? tenantId, string kind, string normalized)
        {
            using var hmac = new HMACSHA256(_hashKey);
            var bytes = hmac.ComputeHash(Encoding.UTF8.GetBytes($"{tenantId}|{kind}|{normalized}"));
            return Convert.ToHexString(bytes).ToLowerInvariant();
        }
    }
}
