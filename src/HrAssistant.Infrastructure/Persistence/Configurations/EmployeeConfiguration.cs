using HrAssistant.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HrAssistant.Infrastructure.Persistence.Configurations;

public class EmployeeConfiguration : IEntityTypeConfiguration<Employee>
{
    public void Configure(EntityTypeBuilder<Employee> b)
    {
        b.ToTable("Employees");
        b.HasKey(e => e.Id);
        b.Property(e => e.EmployeeCode).HasMaxLength(16).IsRequired();
        b.HasIndex(e => e.EmployeeCode).IsUnique();
        b.Property(e => e.FullName).HasMaxLength(200).IsRequired();
        b.Property(e => e.Email).HasMaxLength(256).IsRequired();
        b.HasIndex(e => e.Email).IsUnique();
        b.Property(e => e.Department).HasMaxLength(100).IsRequired();
        b.Property(e => e.JobTitle).HasMaxLength(100).IsRequired();
        b.Property(e => e.JoiningDate).HasColumnType("date");
        b.Property(e => e.EmploymentStatus).HasConversion<string>().HasMaxLength(32).IsRequired();
        b.Property(e => e.AnnualLeaveBalance).HasPrecision(5, 1);
        b.Property(e => e.SickLeaveBalance).HasPrecision(5, 1);
        b.Property(e => e.MonthlySalary).HasPrecision(10, 2);
    }
}
