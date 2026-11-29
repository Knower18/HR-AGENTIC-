using HrAssistant.Application.Common.Interfaces;
using HrAssistant.Application.Common.Models;
using HrAssistant.Application.Common.Validation;
using HrAssistant.Domain;
using HrAssistant.Domain.Entities;
using HrAssistant.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace HrAssistant.Application.Employees;

/// <summary>
/// Employee use cases. Resource-ownership rules are enforced here (not in controllers) so the same
/// checks apply whether the caller is a REST controller or an AI tool.
/// </summary>
public class EmployeeService
{
    private const int MaxPageSize = 100;

    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IPasswordHasher _hasher;
    private readonly IDateTimeProvider _clock;

    public EmployeeService(IAppDbContext db, ICurrentUser currentUser, IPasswordHasher hasher, IDateTimeProvider clock)
    {
        _db = db;
        _currentUser = currentUser;
        _hasher = hasher;
        _clock = clock;
    }

    // ---------- Queries ----------

    public async Task<PagedResult<EmployeeDto>> ListAsync(string? search, string? department, int page, int pageSize, CancellationToken ct = default)
    {
        RequireHr();

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var query = _db.Employees.Include(e => e.User).AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(e =>
                e.FullName.Contains(term) ||
                e.Email.Contains(term) ||
                e.EmployeeCode.Contains(term) ||
                e.JobTitle.Contains(term));
        }

        if (!string.IsNullOrWhiteSpace(department))
            query = query.Where(e => e.Department == department.Trim());

        var total = await query.CountAsync(ct);
        var entities = await query
            .OrderBy(e => e.EmployeeCode)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var items = entities.Select(EmployeeDto.FromEntity).ToList();
        return new PagedResult<EmployeeDto>(items, total, page, pageSize);
    }

    public async Task<EmployeeDto> GetMyProfileAsync(CancellationToken ct = default)
    {
        if (_currentUser.EmployeeId is null)
            throw new NotFoundException("No employee record is linked to your user account.");

        var employee = await LoadAsync(_currentUser.EmployeeId.Value, track: false, ct);
        return EmployeeDto.FromEntity(employee);
    }

    public async Task<EmployeeDto> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        EnsureCanReadEmployee(id);
        var employee = await LoadAsync(id, track: false, ct);
        return EmployeeDto.FromEntity(employee);
    }

    public async Task<EmployeeDto> GetByCodeAsync(string employeeCode, CancellationToken ct = default)
    {
        var code = (employeeCode ?? string.Empty).Trim().ToUpperInvariant();
        var employee = await _db.Employees.Include(e => e.User).AsNoTracking()
            .FirstOrDefaultAsync(e => e.EmployeeCode == code, ct)
            ?? throw new NotFoundException("Employee", code);

        EnsureCanReadEmployee(employee.Id);
        return EmployeeDto.FromEntity(employee);
    }

    public Task<List<string>> GetDepartmentsAsync(CancellationToken ct = default) =>
        _db.Employees.AsNoTracking()
            .Select(e => e.Department)
            .Distinct()
            .OrderBy(d => d)
            .ToListAsync(ct);

    // ---------- Commands (HrOnly) ----------

    public async Task<EmployeeDto> CreateAsync(CreateEmployeeRequest request, CancellationToken ct = default)
    {
        RequireHr();

        var v = new Validator()
            .RequireNotEmpty("fullName", request.FullName)
            .RequireEmail("email", request.Email)
            .RequireNotEmpty("department", request.Department, 100)
            .RequireNotEmpty("jobTitle", request.JobTitle, 100)
            .Require("joiningDate", request.JoiningDate.HasValue, "joiningDate is required.")
            .RequireRange("annualLeaveBalance", request.AnnualLeaveBalance, 0, 365)
            .RequireRange("sickLeaveBalance", request.SickLeaveBalance, 0, 365)
            .RequireRange("salaryBand", request.SalaryBand, 1, 5)
            .RequireRange("monthlySalary", request.MonthlySalary, 0, 1_000_000);

        var createAccount = request.CreateUserAccount == true;
        if (createAccount)
        {
            v.Require("password", !string.IsNullOrWhiteSpace(request.Password) && request.Password.Length >= 8,
                "password must be at least 8 characters when createUserAccount is true.");
            v.Require("role", request.Role != Role.Admin || _currentUser.Role == Role.Admin,
                "Only an Admin can create Admin accounts.");
        }
        v.ThrowIfInvalid();

        var email = request.Email.Trim().ToLowerInvariant();
        await EnsureEmailAvailableAsync(email, exceptEmployeeId: null, ct);

        var now = _clock.UtcNow;
        var employee = new Employee
        {
            EmployeeCode = await NextEmployeeCodeAsync(ct),
            FullName = request.FullName.Trim(),
            Email = email,
            Department = request.Department.Trim(),
            JobTitle = request.JobTitle.Trim(),
            JoiningDate = request.JoiningDate!.Value,
            EmploymentStatus = request.EmploymentStatus ?? EmploymentStatus.Active,
            AnnualLeaveBalance = request.AnnualLeaveBalance ?? 21,
            SickLeaveBalance = request.SickLeaveBalance ?? 10,
            SalaryBand = request.SalaryBand,
            MonthlySalary = request.MonthlySalary,
            CreatedAt = now,
            UpdatedAt = now
        };

        if (createAccount)
        {
            employee.User = new User
            {
                Email = email,
                PasswordHash = _hasher.Hash(request.Password!),
                Role = request.Role ?? Role.Employee,
                IsActive = true,
                CreatedAt = now
            };
        }

        _db.Employees.Add(employee);
        await _db.SaveChangesAsync(ct);
        return EmployeeDto.FromEntity(employee);
    }

    public async Task<EmployeeDto> UpdateAsync(Guid id, UpdateEmployeeRequest request, CancellationToken ct = default)
    {
        RequireHr();

        new Validator()
            .RequireNotEmpty("fullName", request.FullName)
            .RequireEmail("email", request.Email)
            .RequireNotEmpty("department", request.Department, 100)
            .RequireNotEmpty("jobTitle", request.JobTitle, 100)
            .Require("joiningDate", request.JoiningDate.HasValue, "joiningDate is required.")
            .Require("employmentStatus", request.EmploymentStatus.HasValue, "employmentStatus is required.")
            .Require("annualLeaveBalance", request.AnnualLeaveBalance.HasValue, "annualLeaveBalance is required.")
            .Require("sickLeaveBalance", request.SickLeaveBalance.HasValue, "sickLeaveBalance is required.")
            .RequireRange("annualLeaveBalance", request.AnnualLeaveBalance, 0, 365)
            .RequireRange("sickLeaveBalance", request.SickLeaveBalance, 0, 365)
            .RequireRange("salaryBand", request.SalaryBand, 1, 5)
            .RequireRange("monthlySalary", request.MonthlySalary, 0, 1_000_000)
            .Require("role", request.Role != Role.Admin || _currentUser.Role == Role.Admin, "Only an Admin can grant the Admin role.")
            .ThrowIfInvalid();

        var employee = await LoadAsync(id, track: true, ct);
        var email = request.Email.Trim().ToLowerInvariant();
        await EnsureEmailAvailableAsync(email, exceptEmployeeId: id, ct);

        employee.FullName = request.FullName.Trim();
        employee.Email = email;
        employee.Department = request.Department.Trim();
        employee.JobTitle = request.JobTitle.Trim();
        employee.JoiningDate = request.JoiningDate!.Value;
        employee.EmploymentStatus = request.EmploymentStatus!.Value;
        employee.AnnualLeaveBalance = request.AnnualLeaveBalance!.Value;
        employee.SickLeaveBalance = request.SickLeaveBalance!.Value;
        employee.SalaryBand = request.SalaryBand;
        employee.MonthlySalary = request.MonthlySalary;
        employee.UpdatedAt = _clock.UtcNow;

        if (employee.User is not null)
        {
            employee.User.Email = email;
            if (request.Role is { } role) employee.User.Role = role;
        }

        await _db.SaveChangesAsync(ct);
        return EmployeeDto.FromEntity(employee);
    }

    /// <summary>Soft delete: marks the employee Terminated and deactivates the linked login (if any).</summary>
    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        RequireHr();

        var employee = await LoadAsync(id, track: true, ct);
        if (employee.Id == _currentUser.EmployeeId)
            throw new BusinessRuleException("You cannot terminate your own employee record.");

        employee.EmploymentStatus = EmploymentStatus.Terminated;
        employee.UpdatedAt = _clock.UtcNow;
        if (employee.User is not null) employee.User.IsActive = false;

        await _db.SaveChangesAsync(ct);
    }

    // ---------- Helpers ----------

    private void RequireHr()
    {
        if (!_currentUser.IsHr) throw new ForbiddenException("This action requires the HR Manager or Admin role.");
    }

    /// <summary>Employees may only read their own record; HR roles may read any.</summary>
    private void EnsureCanReadEmployee(Guid employeeId)
    {
        if (_currentUser.IsHr) return;
        if (_currentUser.EmployeeId != employeeId)
            throw new ForbiddenException("You can only view your own employee profile.");
    }

    private async Task<Employee> LoadAsync(Guid id, bool track, CancellationToken ct)
    {
        var query = _db.Employees.Include(e => e.User);
        var employee = track
            ? await query.FirstOrDefaultAsync(e => e.Id == id, ct)
            : await query.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct);
        return employee ?? throw new NotFoundException("Employee", id);
    }

    private async Task EnsureEmailAvailableAsync(string email, Guid? exceptEmployeeId, CancellationToken ct)
    {
        var employeeTaken = await _db.Employees.AnyAsync(e => e.Email == email && e.Id != exceptEmployeeId, ct);
        var userTaken = await _db.Users.AnyAsync(u => u.Email == email && u.EmployeeId != exceptEmployeeId, ct);
        if (employeeTaken || userTaken)
            throw new ConflictException($"The e-mail '{email}' is already in use.");
    }

    /// <summary>Generates the next code in the EMP-1001 sequence.</summary>
    private async Task<string> NextEmployeeCodeAsync(CancellationToken ct)
    {
        var codes = await _db.Employees.Select(e => e.EmployeeCode).ToListAsync(ct);
        var max = codes
            .Select(c => int.TryParse(c.Replace("EMP-", string.Empty), out var n) ? n : 0)
            .DefaultIfEmpty(1000)
            .Max();
        return $"EMP-{Math.Max(max, 1000) + 1}";
    }
}
