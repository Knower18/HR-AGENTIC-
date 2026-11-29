namespace HrAssistant.Domain.Entities;

public class User
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public Role Role { get; set; } = Role.Employee;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }

    public Guid? EmployeeId { get; set; }
    public Employee? Employee { get; set; }
}
