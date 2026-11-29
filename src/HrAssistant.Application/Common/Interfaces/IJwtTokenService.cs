using HrAssistant.Domain.Entities;

namespace HrAssistant.Application.Common.Interfaces;

public interface IJwtTokenService
{
    /// <summary>Creates a signed JWT carrying sub, email, role and employeeId claims.</summary>
    (string Token, DateTime ExpiresAt) CreateToken(User user);
}
