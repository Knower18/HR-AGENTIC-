using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

using HrAssistant.Application.Common.Interfaces;
using HrAssistant.Domain.Entities;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace HrAssistant.Infrastructure.Identity;

public class JwtTokenService : IJwtTokenService
{
    // Claim names are kept short and stable (no ClaimTypes URI mapping) — the API reads them back with the same names.
    public const string RoleClaim = "role";
    public const string EmployeeIdClaim = "employeeId";

    private readonly JwtOptions _options;
    private readonly IDateTimeProvider _clock;

    public JwtTokenService(IOptions<JwtOptions> options, IDateTimeProvider clock)
    {
        _options = options.Value;
        _clock = clock;
    }

    public (string Token, DateTime ExpiresAt) CreateToken(User user)
    {
        var now = _clock.UtcNow;
        var expires = now.AddMinutes(_options.ExpiryMinutes);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new(RoleClaim, user.Role.ToString()),
        };
        if (user.EmployeeId is { } employeeId)
            claims.Add(new Claim(EmployeeIdClaim, employeeId.ToString()));

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.Key));
        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            notBefore: now,
            expires: expires,
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        return (new JwtSecurityTokenHandler().WriteToken(token), expires);
    }
}
