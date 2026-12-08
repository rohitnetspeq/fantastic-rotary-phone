using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.DTOs.Dashboard;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Application.Interfaces.Permission;
using ATOGRegistration.Caching;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Shared.Models;
using System.Data.Common;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace ATOGRegistration.Infrastructure.Services
{
    public class AccountService : IAccountService
    {
        private readonly UserManager<IdentityUser> userManager;
        private readonly RoleManager<IdentityRole> roleManager;
        private readonly IConfiguration _configuration;
        private readonly ApplicationDbContext _db;
        private readonly IEmailService _emailService;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly ILogger<AccountService> _logger;
        private readonly ICacheService _cache;
        private readonly IUserRoleProvider _roleProvider;

        public AccountService(UserManager<IdentityUser> userManager,
            RoleManager<IdentityRole> roleManager, IConfiguration configuration, ApplicationDbContext applicationDbContext, IEmailService emailService, IHttpContextAccessor httpContextAccessor, ILogger<AccountService> logger, ICacheService cache,
            IUserRoleProvider roleProvider)
        {
            this.userManager = userManager;
            this.roleManager = roleManager;
            _configuration = configuration;
            _db = applicationDbContext;
            _emailService = emailService;
            _httpContextAccessor = httpContextAccessor;
            _logger = logger;
            _cache = cache;
            _roleProvider = roleProvider;
        }

        //public async Task<Result<TokenDto>> LoginAsync(LoginDto login)
        //{
        //    try
        //    {
        //        var user = await userManager.FindByNameAsync(login.Username);
        //        if (user != null && await userManager.CheckPasswordAsync(user, login.Password))
        //        {
        //            // Verify user status by directly querying the database
        //            var parId = new SqlParameter("@Id", user.Id);
        //            var userDetail = await _db.Users
        //                .Where(x => x.Id == user.Id)
        //                .Select(x => new
        //                {
        //                    ID = x.Id,
        //                    Email = x.Email,
        //                    UserName = x.UserName,
        //                    ProfileName = EF.Property<string>(x, "ProfileName"),
        //                    Status = EF.Property<bool>(x, "IsActive")
        //                })
        //                .FirstOrDefaultAsync();

        //            if (userDetail == null)
        //            {
        //                return Result<TokenDto>.Fail("Invalid username or password.");
        //            }
        //            if (!userDetail.Status)
        //            {
        //                return Result<TokenDto>.Fail("User account is not active.");
        //            }

        //            var userRoles = await userManager.GetRolesAsync(user);

        //            var authClaims = new List<Claim>
        //            {
        //                new Claim(ClaimTypes.Name, user.UserName!),
        //                new Claim(ClaimTypes.NameIdentifier, user.Id),
        //                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        //            };

        //            foreach (var userRole in userRoles)
        //            {
        //                authClaims.Add(new Claim(ClaimTypes.Role, userRole));
        //            }

        //            var authSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_configuration["TokenAuthentication:SecretKey"]!));

        //            // Generating token with options & claims
        //            var token = new JwtSecurityToken(
        //                issuer: _configuration["TokenAuthentication:Issuer"],
        //                audience: _configuration["TokenAuthentication:Audience"],
        //                expires: DateTime.Now.AddHours(3),
        //                claims: authClaims,
        //                signingCredentials: new SigningCredentials(authSigningKey, SecurityAlgorithms.HmacSha256)
        //                );

        //            var tokenModel = new TokenDto()
        //            {
        //                token = new JwtSecurityTokenHandler().WriteToken(token),
        //                expiration = token.ValidTo,
        //                userid = user.Id,
        //                username = user.UserName!,
        //                profileName = userDetail.ProfileName,
        //                email = userDetail.Email,
        //                roles = userRoles.ToArray()
        //            };

        //            return Result<TokenDto>.Succeed(tokenModel);
        //        }
        //        return Result<TokenDto>.Fail("Invalid username or password");
        //    }
        //    catch (Exception ex)
        //    {
        //        return Result<TokenDto>.Fail($"Error: {ex.Message}");
        //    }
        //}


        public async Task<Result<TokenDto>> LoginAsync(LoginDto login)
        {
            try
            {
                var user = await userManager.FindByNameAsync(login.Username);
                if (user != null && await userManager.CheckPasswordAsync(user, login.Password))
                {

                    var parId = new SqlParameter("@Id", user.Id);
                    var userDetail = await GetUserDetailAsync(user.Id);

                    if (userDetail == null)
                    {
                        return Result<TokenDto>.Fail("Invalid username or password.");
                    }
                    if (!userDetail.Status)
                    {
                        return Result<TokenDto>.Fail("User account is not active.");
                    }

                    var tokenModel = await GenerateTokenAsync(user);

                    return Result<TokenDto>.Succeed(tokenModel);
                }
                return Result<TokenDto>.Fail("Invalid username or password");
            }
            catch (Exception ex)
            {
                return Result<TokenDto>.Fail($"Error: {ex.Message}");
            }
        }

        public async Task<Result<IEnumerable<UserViewDto>>> GetUsersAsync()
        {
            try
            {
                var users = await _db.Users
                    .Select(user => new UserViewDto
                    {
                        UserId = user.Id,
                        UserName = user.UserName,
                        Email = user.Email,
                        // Grabs the first role name associated with this user from the Identity tables
                        Role = _db.UserRoles
                            .Where(ur => ur.UserId == user.Id)
                            .Join(_db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r.Name)
                            .FirstOrDefault() ?? string.Empty
                    })
                    .ToListAsync();

                return Result<IEnumerable<UserViewDto>>.Succeed(users);

            }
            catch (Exception ex)
            {

                return Result<IEnumerable<UserViewDto>>.Fail($"Error: {ex.Message}");
            }
        }
        public async Task<Result<UserViewDto>> GetUserByIDAsync(string id)
        {
            var user = await userManager.FindByIdAsync(id);

            if (user == null)
            {
                return Result<UserViewDto>.Fail("User not found");
            }

            // 2. Get all roles assigned to this user
            var roles = await userManager.GetRolesAsync(user);

            // 3. Map to your DTO
            var userView = new UserViewDto
            {
                UserId = user.Id,
                UserName = user.UserName,
                Email = user.Email,
                Role = roles.FirstOrDefault() // Gets the first role name string (or null if none)
            };

            return Result<UserViewDto>.Succeed(userView);
        }

        public async Task<Result> ChangePasswordAsync(string id, ChangePasswordDto model)
        {
            var user = await userManager.FindByIdAsync(id);
            if (user is null)
            {
                return Result.Fail("User not found");
            }

            var result = await userManager.ChangePasswordAsync(user, model.CurrentPassword, model.NewPassword);
            if (result.Succeeded)
            {
                return Result.Succeed("Password updated successfully");
            }
            else
            {
                return Result.Fail(result.Errors.Select(e => e.Description).FirstOrDefault() ?? "Failed to update password");
            }
        }

        public async Task<Result> ForgotPasswordAsync(ForgotPasswordRequest request)
        {
            try
            {
                // Find user by email
                var user = await userManager.FindByEmailAsync(request.Email);
                if (user == null)
                {
                    _logger.LogInformation("Password reset requested for non-existent email: {Email}", request.Email);
                    return Result.Succeed("If an account with that email exists, a password reset link has been sent.");
                }

                _logger.LogInformation("Password reset requested for user: {Username} ({Email})", user.UserName, user.Email);

                // Generate password reset token
                var resetToken = await userManager.GeneratePasswordResetTokenAsync(user);

                // Build the reset link
                var resetLink = BuildPasswordResetLink(user.Email!, resetToken);

                // Send password reset email
                var emailSent = await _emailService.SendPasswordResetEmailAsync(
                    user.Email!,
                    user.UserName!,
                    resetToken,
                    resetLink
                );

                if (!emailSent)
                {
                    _logger.LogWarning("Failed to send password reset email to user: {Username} ({Email}). " +
                        "User will need to use alternative recovery method or contact support.",
                        user.UserName, user.Email);
                }
                else
                {
                    _logger.LogInformation("Password reset email sent successfully to: {Email}", user.Email);
                }

                return Result.Succeed("If an account with that email exists, a password reset link has been sent.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while processing forgot password request for email: {Email}", request.Email);
                return Result.Fail($"An error occurred while processing your request: {ex.Message}");
            }
        }

        private string BuildPasswordResetLink(string email, string token)
        {
            //var request = _httpContextAccessor?.HttpContext?.Request;
            //if (request != null)
            //{
            //    var scheme = request.Scheme;
            //    var host = request.Host;
            //    return $"{scheme}://{host}/account/reset-password?token={Uri.EscapeDataString(token)}&email={Uri.EscapeDataString(email)}";
            //}

            // Fallback if HttpContext is not available
            var baseUrl = _configuration["AppSettings:BaseUrl"] ?? "https://yourapp.com";
            return $"{baseUrl}/account/reset-password?token={Uri.EscapeDataString(token)}&email={Uri.EscapeDataString(email)}";
        }

        private string BuildAppLink()
        {
            //var request = _httpContextAccessor?.HttpContext?.Request;
            //if (request != null)
            //{
            //    var scheme = request.Scheme;
            //    var host = request.Host;
            //    return $"{scheme}://{host}/account/login";
            //}

            // Fallback if HttpContext is not available
            var baseUrl = _configuration["AppSettings:BaseUrl"] ?? "https://yourapp.com";
            return $"{baseUrl}/account/login";
        }

        public async Task<Result> ResetPasswordAsync(ResetPasswordRequest request)
        {
            try
            {
                // Validate input
                if (string.IsNullOrEmpty(request.Email) || string.IsNullOrEmpty(request.Token) || string.IsNullOrEmpty(request.NewPassword))
                {
                    _logger.LogWarning("Invalid reset password request - missing required fields");
                    return Result.Fail("Invalid request. All fields are required.");
                }

                // Find user by email
                var user = await userManager.FindByEmailAsync(request.Email);
                if (user == null)
                {
                    _logger.LogInformation("Password reset attempted for non-existent email: {Email}", request.Email);
                    return Result.Fail("User not found.");
                }

                _logger.LogInformation("Attempting to reset password for user: {Username} ({Email})", user.UserName, user.Email);

                // Reset the password using the token
                var result = await userManager.ResetPasswordAsync(user, request.Token, request.NewPassword);

                if (!result.Succeeded)
                {
                    var errors = string.Join(", ", result.Errors.Select(e => e.Description));
                    _logger.LogWarning("Password reset failed for user: {Username} ({Email}). Errors: {Errors}",
                        user.UserName, user.Email, errors);
                    return Result.Fail($"Password reset failed. {errors}");
                }

                _logger.LogInformation("Password successfully reset for user: {Username} ({Email})", user.UserName, user.Email);
                return Result.Succeed("Your password has been reset successfully. You can now log in with your new password.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while resetting password for email: {Email}", request.Email);
                return Result.Fail($"An error occurred while resetting your password: {ex.Message}");
            }
        }

        public async Task<Result<IEnumerable<RoleViewModel>>> GetRolesAsync()
        {
            try
            {
                var roles = await roleManager.Roles
                    .Where(x => x.Name != "ATOGRegistration SuperAdmin")
                    .ToListAsync();
                return Result<IEnumerable<RoleViewModel>>.Succeed(roles.Select(r => new RoleViewModel { ID = r.Id, Name = r.Name! }).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while retrieving roles.");
                return Result<IEnumerable<RoleViewModel>>.Fail($"An error occurred while retrieving roles: {ex.Message}");
            }
        }

        public async Task<Result<TokenDto>> RefreshTokenAsync(string rawRefreshToken, string? ipAddress, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(rawRefreshToken))
            {
                return Result<TokenDto>.Fail("Refresh token is required.");
            }

            try
            {
                var tokenHash = HashRefreshToken(rawRefreshToken.Trim());

                var existingToken = await _db.utblRefreshTokens
                    .FirstOrDefaultAsync(x => x.TokenHash == tokenHash, cancellationToken);

                if (existingToken == null)
                {
                    return Result<TokenDto>.Fail("Invalid refresh token.");
                }

                // Check for Replay Attack: If token was already revoked, revoke entire token family for this user
                if (existingToken.RevokedOn != null)
                {
                    var activeTokens = await _db.utblRefreshTokens
                        .Where(x => x.UserID == existingToken.UserID && x.RevokedOn == null && x.ExpiresOn > DateTime.UtcNow)
                        .ToListAsync(cancellationToken);

                    foreach (var token in activeTokens)
                    {
                        token.RevokedOn = DateTime.UtcNow;
                        token.RevokedByIp = ipAddress;
                    }

                    await _db.SaveChangesAsync(cancellationToken);

                    return Result<TokenDto>.Fail("Refresh token has been revoked. Security alert: All sessions terminated.");
                }

                // Check expiration
                if (DateTime.UtcNow >= existingToken.ExpiresOn)
                {
                    return Result<TokenDto>.Fail("Refresh token has expired.");
                }

                var user = await userManager.FindByIdAsync(existingToken.UserID);

                if (user == null)
                {
                    return Result<TokenDto>.Fail("User account not found or inactive.");
                }

                // Rotate Refresh Token
                var newRawRefreshToken = GenerateRefreshTokenString();
                var newTokenHash = HashRefreshToken(newRawRefreshToken);
                var newRefreshTokenExpiresOn = DateTime.UtcNow.AddDays(7);

                existingToken.RevokedOn = DateTime.UtcNow;
                existingToken.RevokedByIp = ipAddress;
                existingToken.ReplacedByTokenHash = newTokenHash;

                var newRefreshTokenRecord = new utblRefreshToken
                {
                    UserID = user.Id,
                    TokenHash = newTokenHash,
                    CreatedOn = DateTime.UtcNow,
                    ExpiresOn = newRefreshTokenExpiresOn,
                    CreatedByIp = ipAddress
                };

                _db.utblRefreshTokens.Add(newRefreshTokenRecord);
                await _db.SaveChangesAsync(cancellationToken);

                // Generate new access token
                var tokenDto = await GenerateAccessTokenOnlyAsync(user);
                tokenDto.RefreshToken = newRawRefreshToken;
                tokenDto.RefreshTokenExpiration = newRefreshTokenExpiresOn;

                return Result<TokenDto>.Succeed(tokenDto, "Token refreshed successfully.");
            }
            catch (Exception ex)
            {
                return Result<TokenDto>.Fail($"Unable to refresh token: {ex.Message}");
            }
        }

        public async Task<Result<bool>> RevokeTokenAsync(string rawRefreshToken, string? ipAddress, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(rawRefreshToken))
            {
                return Result<bool>.Fail("Refresh token is required.");
            }

            try
            {
                var tokenHash = HashRefreshToken(rawRefreshToken.Trim());

                var existingToken = await _db.utblRefreshTokens
                    .FirstOrDefaultAsync(x => x.TokenHash == tokenHash, cancellationToken);

                if (existingToken == null || existingToken.RevokedOn != null)
                {
                    return Result<bool>.Succeed(true, "Token already revoked or not found.");
                }

                existingToken.RevokedOn = DateTime.UtcNow;
                existingToken.RevokedByIp = ipAddress;

                await _db.SaveChangesAsync(cancellationToken);

                return Result<bool>.Succeed(true, "Token revoked successfully.");
            }
            catch (Exception ex)
            {
                return Result<bool>.Fail($"Unable to revoke token: {ex.Message}");
            }
        }

        private async Task<TokenDto> GenerateAccessTokenOnlyAsync(IdentityUser user)
        {
            // The configured role source: Identity roles, plus the synced sign-on directory's when SSO is used
            var userRoles = (await _roleProvider.GetRolesAsync(user.Id)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

            var authClaims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, user.Id),
                new Claim(ClaimTypes.Name, user.UserName!),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            };

            foreach (var userRole in userRoles)
            {
                authClaims.Add(new Claim(ClaimTypes.Role, userRole));
            }

            var authSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(
                    _configuration["TokenAuthentication:SecretKey"]!));

            // Short-lived 15-minute access token
            var expiration = DateTime.UtcNow.AddMinutes(15);

            var token = new JwtSecurityToken(
                issuer: _configuration["TokenAuthentication:Issuer"],
                audience: _configuration["TokenAuthentication:Audience"],
                expires: expiration,
                claims: authClaims,
                signingCredentials: new SigningCredentials(
                    authSigningKey,
                    SecurityAlgorithms.HmacSha256)
            );

            var userDetail = await GetUserDetailAsync(user.Id);

            return new TokenDto()
            {
                token = new JwtSecurityTokenHandler().WriteToken(token),
                expiration = token.ValidTo,
                userid = user.Id,
                username = user.UserName!,
                profileName = userDetail?.ProfileName!,
                email = userDetail?.Email!,
                roles = userRoles.ToArray()
            };
        }

        private static string HashRefreshToken(string rawToken)
        {
            var bytes = Encoding.UTF8.GetBytes(rawToken);
            var hashBytes = SHA256.HashData(bytes);
            return Convert.ToHexString(hashBytes).ToLowerInvariant();
        }

        private static string GenerateRefreshTokenString()
        {
            var bytes = new byte[64];
            using var rng = RandomNumberGenerator.Create();
            rng.GetBytes(bytes);
            return Convert.ToBase64String(bytes).Replace("+", "-").Replace("/", "_").Replace("=", "");
        }

        public async Task<Result<TokenDto>> ExternalSessionAsync(ExternalIdentityDto identity, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(identity.Provider) || string.IsNullOrWhiteSpace(identity.Subject))
                return Result<TokenDto>.Fail("The sign-in could not be completed.");

            // Linked before (AspNetUserLogins), else the account made earlier with the provider's id
            var user = await userManager.FindByLoginAsync(identity.Provider, identity.Subject);
            if (user == null && identity.SubjectAsUserId)
            {
                user = await userManager.FindByIdAsync(identity.Subject);
                if (user != null)
                    await userManager.AddLoginAsync(user, new UserLoginInfo(identity.Provider, identity.Subject, identity.ProviderName));
            }

            if (user == null)
            {
                // Staff (roles from the synced directory) and people whose claims hold a configured role (e.g. Citizen) always;
                // anyone else only when accounts may be created for them
                var mayCreate = identity.DirectoryUser || identity.GrantedClaimRoles.Count > 0 || identity.CreateUser;
                if (!mayCreate)
                    return Result<TokenDto>.Fail($"You have no access to this application through {identity.ProviderName}. Ask the help desk.");
                var created = await CreateExternalUserAsync(identity, cancellationToken);
                if (!created.IsSuccess)
                    return Result<TokenDto>.Fail(created.Message ?? "Your account could not be created.");
                user = created.Data!;
            }

            var detail = await GetUserDetailAsync(user.Id);
            if (detail == null || !detail.Status)
                return Result<TokenDto>.Fail("User account is not active.");

            if (identity.ClaimRolesKnown)
                await SyncClaimRolesAsync(user, identity);

            _logger.LogInformation("User {User} signed in through {Provider}", user.Id, identity.Provider);
            var roles = (await _roleProvider.GetRolesAsync(user.Id)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            return Result<TokenDto>.Succeed(new TokenDto
            {
                userid = user.Id,
                username = user.UserName!,
                profileName = detail.ProfileName ?? user.UserName!,
                email = detail.Email ?? string.Empty,
                roles = roles
            });
        }

        /// <summary>
        /// The roles the provider's claims decide (the configured names only, e.g. Citizen): added when the claims hold
        /// them, removed when they no longer do. Other roles of the account are left alone.
        /// </summary>
        private async Task SyncClaimRolesAsync(IdentityUser user, ExternalIdentityDto identity)
        {
            var current = await userManager.GetRolesAsync(user);
            foreach (var role in identity.ClaimRoles)
            {
                var granted = identity.GrantedClaimRoles.Contains(role, StringComparer.OrdinalIgnoreCase);
                var held = current.Contains(role, StringComparer.OrdinalIgnoreCase);
                IdentityResult? result = null;
                if (granted && !held)
                {
                    if (await roleManager.FindByNameAsync(role) == null)
                        await roleManager.CreateAsync(new IdentityRole { Name = role });
                    result = await userManager.AddToRoleAsync(user, role);
                }
                else if (!granted && held)
                {
                    result = await userManager.RemoveFromRoleAsync(user, role);
                }
                if (result is { Succeeded: false })
                    _logger.LogWarning("Updating the role {Role} of {User} from the sign-in failed: {Error}", role, user.Id, result.Errors.FirstOrDefault()?.Description);
            }
        }

        /// <summary>
        /// A new account for a person the provider vouched for: no password (they sign in through the provider), the
        /// provider's id as its id when asked, and the new-user role unless their roles come from the synced directory.
        /// </summary>
        private async Task<Result<IdentityUser>> CreateExternalUserAsync(ExternalIdentityDto identity, CancellationToken cancellationToken)
        {
            var userName = !string.IsNullOrWhiteSpace(identity.Email) ? identity.Email.Trim()
                : !string.IsNullOrWhiteSpace(identity.Phone) ? Digits(identity.Phone)
                : $"{identity.Provider}_{identity.Subject}";
            if (await userManager.FindByNameAsync(userName) != null)
                return Result<IdentityUser>.Fail("An account with your e-mail or mobile exists already; ask the help desk to link it.");

            await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
            var user = new IdentityUser
            {
                Id = identity.SubjectAsUserId && identity.Subject.Length <= 450 ? identity.Subject : Guid.NewGuid().ToString(),
                UserName = userName,
                Email = string.IsNullOrWhiteSpace(identity.Email) ? null : identity.Email.Trim(),
                EmailConfirmed = !string.IsNullOrWhiteSpace(identity.Email),
                PhoneNumber = string.IsNullOrWhiteSpace(identity.Phone) ? null : Digits(identity.Phone),
                SecurityStamp = Guid.NewGuid().ToString()
            };
            var result = await userManager.CreateAsync(user);
            // Staff take their roles from the synced directory; others the new-user role when one is set
            var role = identity.DirectoryUser || string.IsNullOrWhiteSpace(identity.NewUserRole) ? null : identity.NewUserRole;
            if (result.Succeeded && role != null && await roleManager.FindByNameAsync(role) == null)
                result = await roleManager.CreateAsync(new IdentityRole { Name = role });
            if (result.Succeeded && role != null)
                result = await userManager.AddToRoleAsync(user, role);
            if (result.Succeeded)
                result = await userManager.AddLoginAsync(user, new UserLoginInfo(identity.Provider, identity.Subject, identity.ProviderName));
            if (!result.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result<IdentityUser>.Fail(result.Errors.FirstOrDefault()?.Description);
            }

            // The account's own columns (name, active), as for officials
            var entry = _db.Entry(user);
            if (entry.Metadata.FindProperty("ProfileName") != null)
                entry.Property("ProfileName").CurrentValue = string.IsNullOrWhiteSpace(identity.Name) ? userName : identity.Name.Trim();
            if (entry.Metadata.FindProperty("IsActive") != null)
                entry.Property("IsActive").CurrentValue = true;
            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            _logger.LogInformation("Account {User} created for a {Provider} sign-in", user.Id, identity.Provider);
            return Result<IdentityUser>.Succeed(user);
        }

        private static string Digits(string value)
        {
            var digits = new string(value.Where(char.IsDigit).ToArray());
            return digits.Length > 10 ? digits[^10..] : digits;
        }

        private async Task<TokenDto> GenerateTokenAsync(IdentityUser user, string? ipAddress = null)
        {
            var tokenDto = await GenerateAccessTokenOnlyAsync(user);

            var rawRefreshToken = GenerateRefreshTokenString();
            var tokenHash = HashRefreshToken(rawRefreshToken);
            var refreshTokenExpiration = DateTime.UtcNow.AddDays(7);

            var refreshTokenRecord = new utblRefreshToken
            {
                UserID = user.Id,
                TokenHash = tokenHash,
                CreatedOn = DateTime.UtcNow,
                ExpiresOn = refreshTokenExpiration,
                CreatedByIp = ipAddress
            };

            _db.utblRefreshTokens.Add(refreshTokenRecord);
            await _db.SaveChangesAsync();

            tokenDto.RefreshToken = rawRefreshToken;
            tokenDto.RefreshTokenExpiration = refreshTokenExpiration;

            return tokenDto;
        }

        private async Task<UserDetail?> GetUserDetailAsync(string userId)
        {
            return await _db.Users
                .Where(x => x.Id == userId)
                .Select(x => new UserDetail
                {
                    UserId = x.Id,
                    Email = x.Email!,
                    UserName = x.UserName!,
                    ProfileName = EF.Property<string>(x, "ProfileName"),
                    Status = EF.Property<bool>(x, "IsActive")
                })
                .FirstOrDefaultAsync();
        }
    }
}
