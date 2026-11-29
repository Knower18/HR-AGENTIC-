using HrAssistant.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HrAssistant.Infrastructure.Persistence.Configurations;

public class LeaveRequestConfiguration : IEntityTypeConfiguration<LeaveRequest>
{
    public void Configure(EntityTypeBuilder<LeaveRequest> b)
    {
        b.ToTable("LeaveRequests");
        b.HasKey(l => l.Id);
        b.Property(l => l.LeaveType).HasConversion<string>().HasMaxLength(32).IsRequired();
        b.Property(l => l.StartDate).HasColumnType("date");
        b.Property(l => l.EndDate).HasColumnType("date");
        b.Property(l => l.DaysRequested).HasPrecision(5, 1);
        b.Property(l => l.Reason).HasMaxLength(1000);
        b.Property(l => l.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        b.Property(l => l.ReviewerComment).HasMaxLength(1000);

        // SQL Server rowversion: optimistic concurrency for approve/reject (409 on conflict).
        b.Property(l => l.RowVersion).IsRowVersion();

        b.HasOne(l => l.Employee)
            .WithMany(e => e.LeaveRequests)
            .HasForeignKey(l => l.EmployeeId)
            .OnDelete(DeleteBehavior.Cascade);

        b.HasOne(l => l.ReviewedBy)
            .WithMany()
            .HasForeignKey(l => l.ReviewedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(l => new { l.EmployeeId, l.Status });
    }
}

public class LeaveAuditLogConfiguration : IEntityTypeConfiguration<LeaveAuditLog>
{
    public void Configure(EntityTypeBuilder<LeaveAuditLog> b)
    {
        b.ToTable("LeaveAuditLogs");
        b.HasKey(a => a.Id);
        b.Property(a => a.Action).HasConversion<string>().HasMaxLength(32).IsRequired();
        b.Property(a => a.OldStatus).HasConversion<string>().HasMaxLength(32);
        b.Property(a => a.NewStatus).HasConversion<string>().HasMaxLength(32).IsRequired();
        b.Property(a => a.Details);   // nvarchar(max) JSON

        b.HasOne(a => a.LeaveRequest)
            .WithMany(l => l.AuditLogs)
            .HasForeignKey(a => a.LeaveRequestId)
            .OnDelete(DeleteBehavior.Cascade);

        b.HasOne(a => a.PerformedBy)
            .WithMany()
            .HasForeignKey(a => a.PerformedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(a => a.LeaveRequestId);
    }
}
