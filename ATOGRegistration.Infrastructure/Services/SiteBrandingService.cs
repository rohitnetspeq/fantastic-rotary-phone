using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Shared.Models;
using System.Text;

namespace ATOGRegistration.Infrastructure.Services
{
    /// <summary>
    /// The site's branding: one row, read by every page (the web app caches it) and changed by the ATOGRegistration SuperAdmin. With no
    /// row yet, neutral defaults are shown.
    /// </summary>
    public class SiteBrandingService : ISiteBrandingService
    {
        private const int RowId = 1;
        private const int MaxLogoBytes = 512 * 1024;

        private readonly ApplicationDbContext _db;
        private readonly ILogger<SiteBrandingService> _logger;

        public SiteBrandingService(ApplicationDbContext db, ILogger<SiteBrandingService> logger)
        {
            _db = db;
            _logger = logger;
        }

        public async Task<SiteBrandingDto> GetAsync(CancellationToken cancellationToken = default)
        {
            var row = await _db.utblGenSiteBrandings.AsNoTracking()
                .Where(b => b.Id == RowId)
                .Select(b => new
                {
                    b.ShortName, b.Tagline, b.FullName, b.DepartmentName, b.LoginDescription, b.BrowserTitle, b.FooterText,
                    b.LogoInitials, HasLogo = b.Logo != null, b.LastModifiedOn
                })
                .FirstOrDefaultAsync(cancellationToken);
            if (row == null)
                return new SiteBrandingDto();

            return new SiteBrandingDto
            {
                ShortName = row.ShortName,
                Tagline = row.Tagline,
                FullName = row.FullName,
                DepartmentName = row.DepartmentName,
                LoginDescription = row.LoginDescription,
                BrowserTitle = row.BrowserTitle,
                FooterText = row.FooterText,
                LogoInitials = row.LogoInitials,
                HasLogo = row.HasLogo,
                Version = row.LastModifiedOn.Ticks
            };
        }

        public async Task<SiteLogoDto?> GetLogoAsync(CancellationToken cancellationToken = default)
        {
            var row = await _db.utblGenSiteBrandings.AsNoTracking()
                .Where(b => b.Id == RowId && b.Logo != null)
                .Select(b => new { b.Logo, b.LogoContentType, b.LastModifiedOn })
                .FirstOrDefaultAsync(cancellationToken);
            return row == null ? null : new SiteLogoDto
            {
                Content = row.Logo!,
                ContentType = row.LogoContentType ?? "image/png",
                Version = row.LastModifiedOn.Ticks
            };
        }

        public async Task<Result<SiteBrandingDto>> SaveAsync(SiteBrandingSaveDto request, string userId, CancellationToken cancellationToken = default)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(request.ShortName))
                    return Result<SiteBrandingDto>.Fail("Enter the short name.");

                byte[]? logo = null;
                string? logoType = null;
                if (!request.RemoveLogo && !string.IsNullOrWhiteSpace(request.LogoBase64))
                {
                    try
                    {
                        logo = Convert.FromBase64String(request.LogoBase64);
                    }
                    catch (FormatException)
                    {
                        return Result<SiteBrandingDto>.Fail("The logo could not be read.");
                    }
                    if (logo.Length == 0 || logo.Length > MaxLogoBytes)
                        return Result<SiteBrandingDto>.Fail($"The logo must be at most {MaxLogoBytes / 1024} KB.");
                    logoType = ImageType(logo);
                    if (logoType == null)
                        return Result<SiteBrandingDto>.Fail("The logo must be a PNG, JPG, WebP or SVG image.");
                }

                var row = await _db.utblGenSiteBrandings.FirstOrDefaultAsync(b => b.Id == RowId, cancellationToken);
                if (row == null)
                {
                    row = new utblGenSiteBranding { Id = RowId };
                    _db.utblGenSiteBrandings.Add(row);
                }
                row.ShortName = request.ShortName.Trim();
                row.Tagline = Clean(request.Tagline);
                row.FullName = Clean(request.FullName);
                row.DepartmentName = Clean(request.DepartmentName);
                row.LoginDescription = Clean(request.LoginDescription);
                row.BrowserTitle = Clean(request.BrowserTitle);
                row.FooterText = Clean(request.FooterText);
                row.LogoInitials = Clean(request.LogoInitials)?.ToUpperInvariant();
                if (request.RemoveLogo)
                {
                    row.Logo = null;
                    row.LogoContentType = null;
                }
                else if (logo != null)
                {
                    row.Logo = logo;
                    row.LogoContentType = logoType;
                }
                row.LastModifiedById = userId;
                row.LastModifiedOn = DateTime.UtcNow;
                await _db.SaveChangesAsync(cancellationToken);

                _logger.LogInformation("Site branding changed by {User}", userId);
                return Result<SiteBrandingDto>.Succeed(await GetAsync(cancellationToken), "Branding saved.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Site branding could not be saved");
                return Result<SiteBrandingDto>.Fail("The branding could not be saved.");
            }
        }

        private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        /// <summary>The image's type from its first bytes (not the browser's word for it), or null when not allowed.</summary>
        private static string? ImageType(byte[] bytes)
        {
            if (bytes.Length > 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)
                return "image/png";
            if (bytes.Length > 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
                return "image/jpeg";
            if (bytes.Length > 12 && Encoding.ASCII.GetString(bytes, 0, 4) == "RIFF" && Encoding.ASCII.GetString(bytes, 8, 4) == "WEBP")
                return "image/webp";
            var head = Encoding.UTF8.GetString(bytes, 0, Math.Min(bytes.Length, 1024)).TrimStart('﻿', ' ', '\r', '\n', '\t');
            if ((head.StartsWith("<svg", StringComparison.OrdinalIgnoreCase) || head.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase))
                && head.Contains("<svg", StringComparison.OrdinalIgnoreCase))
                return "image/svg+xml";
            return null;
        }
    }
}
