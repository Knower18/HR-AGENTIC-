using HrAssistant.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace HrAssistant.Application.Common.Interfaces;

/// <summary>Port to the persistence layer. Implemented by Infrastructure.Persistence.AppDbContext.</summary>
public interface IAppDbContext
{
    DbSet<User> Users { get; }
    DbSet<Employee> Employees { get; }
    DbSet<HrDocument> HrDocuments { get; }
    DbSet<DocumentChunk> DocumentChunks { get; }
    DbSet<LeaveRequest> LeaveRequests { get; }
    DbSet<LeaveAuditLog> LeaveAuditLogs { get; }
    DbSet<Notification> Notifications { get; }
    DbSet<ChatConversation> ChatConversations { get; }
    DbSet<ChatMessage> ChatMessages { get; }
    DbSet<PendingAction> PendingActions { get; }

    /// <summary>Exposed so services can open explicit transactions (leave workflow) and health checks can ping the DB.</summary>
    DatabaseFacade Database { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
