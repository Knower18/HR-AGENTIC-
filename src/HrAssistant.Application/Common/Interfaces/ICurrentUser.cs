using HrAssistant.Domain;

namespace HrAssistant.Application.Common.Interfaces;

/// <summary>The authenticated caller, resolved from JWT claims by the API layer.</summary>
public interface ICurrentUser
{
    Guid UserId { get; }
    string Email { get; }
    Role Role { get; }
    Guid? EmployeeId { get; }
    /// <summary>True for Admin and HrManager.</summary>
    bool IsHr { get; }
    bool IsAuthenticated { get; }
}
