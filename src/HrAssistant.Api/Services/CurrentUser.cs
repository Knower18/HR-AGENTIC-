using System.Security.Claims;
using HrAssistant.Application.Common.Interfaces;
using HrAssistant.Domain;
using HrAssistant.Infrastructure.Identity;
using Microsoft.IdentityModel.JsonWebTokens;

namespace HrAssistant.Api.Services;

/// <summary>Reads the caller's identity from the validated JWT claims on the current request.</summary>
public class CurrentUser : ICurrentUser
{
    private readonly ClaimsPrincipal? _principal;

    public CurrentUser(IHttpContextAccessor accessor)
    {
        _principal = accessor.HttpContext?.User;
    }

    public bool IsAuthenticated => _principal?.Identity?.IsAuthenticated == true;

    public Guid UserId => Guid.TryParse(Claim(JwtRegisteredClaimNames.Sub), out var id) ? id : Guid.Empty;

    public string Email => Claim(JwtRegisteredClaimNames.Email) ?? string.Empty;

    public Role Role => Enum.TryParse<Role>(Claim(JwtTokenService.RoleClaim), out var role) ? role : Role.Employee;

    public Guid? EmployeeId => Guid.TryParse(Claim(JwtTokenService.EmployeeIdClaim), out var id) ? id : null;

    public bool IsHr => IsAuthenticated && Role is Role.Admin or Role.HrManager;

    private string? Claim(string type) => _principal?.FindFirst(type)?.Value;
}
