using Application.Interfaces.JWT_TOKEN;
using Domain.Entities;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace Application.Services.JWT_Token
{
    public class JwtService : IJwtService
    {
        private readonly IConfiguration _config;

        public JwtService(IConfiguration config)
        {
            _config = config;
        }

        public string GenerateAccessToken(User user, List<string> roles, List<string> permissions)
        {
            var claims = new List<Claim>
            {
                new Claim("UserId", user.Id),
                new Claim("TenantId", user.TenantId ?? ""),
                new Claim("CompanyId", user.CompanyId ?? ""),
                new Claim("BranchId", user.BranchId ?? ""),
                new Claim(ClaimTypes.Name, user.Username)
            };

            foreach (var role in roles)
            {
                claims.Add(new Claim(ClaimTypes.Role, role));
            }

            // Permissions are deliberately NOT embedded as claims. A role can hold
            // hundreds of permissions (e.g. 336 for System Configurator); one claim
            // each made the Bearer token tens of KB, so the API rejected the
            // request with "HTTP 431 - Request Header Fields Too Large". Nothing
            // reads these claims: authorization is resolved server-side by
            // IPermissionService (cached per user), so the token stays small and
            // permission changes apply without re-issuing tokens.

            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_config["Jwt:Key"]));

            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

            var expiry = DateTime.UtcNow.AddMinutes(Convert.ToDouble(_config["Jwt:ExpiryMinutes"]));

            var token = new JwtSecurityToken(
                issuer: _config["Jwt:Issuer"],
                audience: _config["Jwt:Audience"],
                claims: claims,
                expires: expiry,
                signingCredentials: creds
            );

            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        public string GenerateRefreshToken()
        {
            return Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        }
    }
}
