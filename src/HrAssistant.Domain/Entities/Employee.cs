namespace HrAssistant.Domain.Entities;

public class Employee
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string EmployeeCode { get; set; } = string.Empty;   // e.g. EMP-1001
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;
    public string JobTitle { get; set; } = string.Empty;
    public DateOnly JoiningDate { get; set; }
    public EmploymentStatus EmploymentStatus { get; set; } = EmploymentStatus.Active;
    public decimal AnnualLeaveBalance { get; set; }
    public decimal SickLeaveBalance { get; set; }

    /// <summary>Confidential compensation (HR roles only; an employee may see their own). Band 1–5 per the Compensation Bands policy.</summary>
    public int? SalaryBand { get; set; }
    /// <summary>Monthly base salary in NWD (fictional currency used by the demo policies).</summary>
    public decimal? MonthlySalary { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    /// <summary>The login account linked to this employee (optional).</summary>
    public User? User { get; set; }
    public ICollection<LeaveRequest> LeaveRequests { get; set; } = new List<LeaveRequest>();
}
