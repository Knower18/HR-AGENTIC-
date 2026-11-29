using HrAssistant.Domain;
using HrAssistant.Domain.Entities;

namespace HrAssistant.Application.Common.Models;

public record EmployeeDto(
    Guid Id,
    string EmployeeCode,
    string FullName,
    string Email,
    string Department,
    string JobTitle,
    DateOnly JoiningDate,
    EmploymentStatus EmploymentStatus,
    decimal AnnualLeaveBalance,
    decimal SickLeaveBalance,
    bool HasUserAccount,
    Role? Role,
    int? SalaryBand,
    decimal? MonthlySalary)
{
    /// <summary>
    /// Requires <see cref="Employee.User"/> to be loaded (or null when there is no account). Compensation is
    /// confidential: EmployeeService only ever returns another person's record to HR roles, and an employee can
    /// only reach their own record, so including it here never leaks it across users.
    /// </summary>
    public static EmployeeDto FromEntity(Employee e) => new(
        e.Id, e.EmployeeCode, e.FullName, e.Email, e.Department, e.JobTitle, e.JoiningDate,
        e.EmploymentStatus, e.AnnualLeaveBalance, e.SickLeaveBalance,
        HasUserAccount: e.User is not null,
        Role: e.User?.Role,
        SalaryBand: e.SalaryBand,
        MonthlySalary: e.MonthlySalary);
}

public class CreateEmployeeRequest
{
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;
    public string JobTitle { get; set; } = string.Empty;
    public DateOnly? JoiningDate { get; set; }
    public EmploymentStatus? EmploymentStatus { get; set; }
    public decimal? AnnualLeaveBalance { get; set; }
    public decimal? SickLeaveBalance { get; set; }
    public int? SalaryBand { get; set; }
    public decimal? MonthlySalary { get; set; }
    public bool? CreateUserAccount { get; set; }
    public string? Password { get; set; }
    public Role? Role { get; set; }
}

public class UpdateEmployeeRequest
{
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;
    public string JobTitle { get; set; } = string.Empty;
    public DateOnly? JoiningDate { get; set; }
    public EmploymentStatus? EmploymentStatus { get; set; }
    public decimal? AnnualLeaveBalance { get; set; }
    public decimal? SickLeaveBalance { get; set; }
    public int? SalaryBand { get; set; }
    public decimal? MonthlySalary { get; set; }
    public Role? Role { get; set; }
}
