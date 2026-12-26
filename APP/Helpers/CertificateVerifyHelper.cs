using Application.DTOs.Training;
using Microsoft.AspNetCore.Mvc;

namespace APP.Helpers
{
    /// <summary>
    /// Builds the public certificate verification URL and its QR code for the certificate print pages.
    /// The host comes from configuration key "PublicBaseUrl" (set it to the public application URL in production);
    /// when it is not configured the current request's scheme and host are used (so it works on localhost in development).
    /// </summary>
    public static class CertificateVerifyHelper
    {
        public static void Prepare(Controller c, CertificateDto cert)
        {
            var path = c.Url.Action("Index", "TrainingCertificateVerify", new { code = cert.VerificationCode }) ?? "";
            var cfg = c.HttpContext.RequestServices.GetService<IConfiguration>();
            var configured = cfg?["PublicBaseUrl"]?.Trim().TrimEnd('/');
            var baseUrl = !string.IsNullOrEmpty(configured) ? configured : $"{c.Request.Scheme}://{c.Request.Host}";
            var url = baseUrl + path;
            c.ViewData["CertVerifyUrl"] = url;
            c.ViewData["CertQrDataUri"] = QrCodeHelper.GeneratePngDataUri(url, 8);
        }
    }
}
