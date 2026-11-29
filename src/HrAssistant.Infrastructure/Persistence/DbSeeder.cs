using HrAssistant.Application.Common.Interfaces;
using HrAssistant.Domain;
using HrAssistant.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace HrAssistant.Infrastructure.Persistence;

/// <summary>
/// Idempotent demo seeding: every account/employee is keyed by e-mail and only inserted when missing,
/// so running it on every startup is safe. Credentials are documented in docs/API-CONTRACT.md.
/// </summary>
public class DbSeeder
{
    private readonly AppDbContext _db;
    private readonly IPasswordHasher _hasher;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<DbSeeder> _logger;

    public DbSeeder(AppDbContext db, IPasswordHasher hasher, IDateTimeProvider clock, ILogger<DbSeeder> logger)
    {
        _db = db;
        _hasher = hasher;
        _clock = clock;
        _logger = logger;
    }

    // Band / salary values sit inside the ranges of the (confidential) Compensation Bands policy document:
    // Band 1 Junior 8,000–12,000 · Band 2 Mid 12,000–18,000 · Band 3 Senior 18,000–26,000 · Band 4 Lead 26,000–34,000 · Band 5 Director 34,000–50,000 NWD/month.
    private sealed record Seed(
        string Email, string Password, Role Role, string? Code, string FullName,
        string Department, string JobTitle, DateOnly Joined, decimal Annual, decimal Sick, int Band, decimal Salary, bool CreateLogin = true);

    private static readonly Seed[] Seeds =
    [
        // Demo accounts from API-CONTRACT.md
        new("admin@demo-hr.local", "Admin123!", Role.Admin, "EMP-0001", "System Administrator", "Operations", "IT Administrator", new(2020, 1, 6), 22, 10, 3, 22000),
        new("hr.manager@demo-hr.local", "Manager123!", Role.HrManager, "EMP-0002", "Nour El-Sayed", "HR", "HR Manager", new(2021, 3, 1), 21, 10, 4, 28000),
        new("sara.ahmed@demo-hr.local", "Employee123!", Role.Employee, "EMP-1001", "Sara Ahmed", "Engineering", "Software Engineer", new(2022, 2, 14), 21, 10, 2, 15500),
        new("omar.khalil@demo-hr.local", "Employee123!", Role.Employee, "EMP-1002", "Omar Khalil", "Finance", "Financial Analyst", new(2021, 9, 1), 24, 10, 2, 14000),
        new("lina.hassan@demo-hr.local", "Employee123!", Role.Employee, "EMP-1003", "Lina Hassan", "Sales", "Account Executive", new(2023, 5, 15), 2, 10, 1, 11000),
        // Extra synthetic employees (no login) so lists, search and departments have data
        new("youssef.mansour@demo-hr.local", "", Role.Employee, "EMP-1004", "Youssef Mansour", "Engineering", "DevOps Engineer", new(2022, 8, 1), 23, 10, 3, 19500, CreateLogin: false),
        new("mariam.fathy@demo-hr.local", "", Role.Employee, "EMP-1005", "Mariam Fathy", "HR", "HR Specialist", new(2023, 1, 9), 22, 10, 2, 13000, CreateLogin: false),
        new("karim.nabil@demo-hr.local", "", Role.Employee, "EMP-1006", "Karim Nabil", "Finance", "Accountant", new(2020, 11, 16), 24, 10, 2, 16000, CreateLogin: false),
        new("dina.samir@demo-hr.local", "", Role.Employee, "EMP-1007", "Dina Samir", "Sales", "Sales Manager", new(2019, 6, 3), 21, 10, 4, 27000, CreateLogin: false),
        new("ahmed.tarek@demo-hr.local", "", Role.Employee, "EMP-1008", "Ahmed Tarek", "Operations", "Operations Coordinator", new(2024, 2, 19), 22, 10, 1, 9500, CreateLogin: false),
    ];

    public async Task SeedAsync(CancellationToken ct = default)
    {
        var existingEmails = (await _db.Employees.Select(e => e.Email).ToListAsync(ct))
            .Concat(await _db.Users.Select(u => u.Email).ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var now = _clock.UtcNow;
        var added = 0;

        // Backfill: databases created before the compensation columns existed get the demo values without a reset.
        var backfilled = 0;
        var seedsByEmail = Seeds.ToDictionary(s => s.Email, StringComparer.OrdinalIgnoreCase);
        foreach (var existing in await _db.Employees.Where(e => e.MonthlySalary == null).ToListAsync(ct))
        {
            if (!seedsByEmail.TryGetValue(existing.Email, out var seed)) continue;
            existing.SalaryBand = seed.Band;
            existing.MonthlySalary = seed.Salary;
            backfilled++;
        }
        if (backfilled > 0)
        {
            await _db.SaveChangesAsync(ct);
            _logger.LogInformation("Backfilled compensation for {Count} existing demo employees", backfilled);
        }

        foreach (var s in Seeds)
        {
            if (existingEmails.Contains(s.Email)) continue;

            var employee = new Employee
            {
                EmployeeCode = s.Code!,
                FullName = s.FullName,
                Email = s.Email,
                Department = s.Department,
                JobTitle = s.JobTitle,
                JoiningDate = s.Joined,
                EmploymentStatus = EmploymentStatus.Active,
                AnnualLeaveBalance = s.Annual,
                SickLeaveBalance = s.Sick,
                SalaryBand = s.Band,
                MonthlySalary = s.Salary,
                CreatedAt = now,
                UpdatedAt = now
            };

            if (s.CreateLogin)
            {
                employee.User = new User
                {
                    Email = s.Email,
                    PasswordHash = _hasher.Hash(s.Password),
                    Role = s.Role,
                    IsActive = true,
                    CreatedAt = now
                };
            }

            _db.Employees.Add(employee);
            added++;
        }

        if (added > 0)
        {
            await _db.SaveChangesAsync(ct);
            _logger.LogInformation("Seeded {Count} demo employees/accounts", added);
        }
        else
        {
            _logger.LogInformation("Demo data already present; nothing to seed");
        }
    }
}
