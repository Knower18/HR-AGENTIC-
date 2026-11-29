using HrAssistant.Domain;
using HrAssistant.Domain.Entities;

namespace HrAssistant.Application.Common.Models;

public record UserDto(Guid Id, string Email, Role Role, string FullName, Guid? EmployeeId, string? EmployeeCode)
{
    public static UserDto FromEntity(User user) => new(
        user.Id,
        user.Email,
        user.Role,
        user.Employee?.FullName ?? user.Email,
        user.EmployeeId,
        user.Employee?.EmployeeCode);
}

public record LoginRequest(string Email, string Password);

public record LoginResponse(string Token, DateTime ExpiresAt, UserDto User);
