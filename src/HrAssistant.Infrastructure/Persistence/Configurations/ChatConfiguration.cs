using HrAssistant.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HrAssistant.Infrastructure.Persistence.Configurations;

public class ChatConversationConfiguration : IEntityTypeConfiguration<ChatConversation>
{
    public void Configure(EntityTypeBuilder<ChatConversation> b)
    {
        b.ToTable("ChatConversations");
        b.HasKey(c => c.Id);
        b.Property(c => c.Title).HasMaxLength(200).IsRequired();

        b.HasOne(c => c.User)
            .WithMany()
            .HasForeignKey(c => c.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        b.HasIndex(c => new { c.UserId, c.UpdatedAt });
    }
}

public class ChatMessageConfiguration : IEntityTypeConfiguration<ChatMessage>
{
    public void Configure(EntityTypeBuilder<ChatMessage> b)
    {
        b.ToTable("ChatMessages");
        b.HasKey(m => m.Id);
        b.Property(m => m.Role).HasConversion<string>().HasMaxLength(16).IsRequired();
        b.Property(m => m.Content).IsRequired();

        b.HasOne(m => m.Conversation)
            .WithMany(c => c.Messages)
            .HasForeignKey(m => m.ConversationId)
            .OnDelete(DeleteBehavior.Cascade);

        b.HasIndex(m => new { m.ConversationId, m.CreatedAt });
    }
}

public class PendingActionConfiguration : IEntityTypeConfiguration<PendingAction>
{
    public void Configure(EntityTypeBuilder<PendingAction> b)
    {
        b.ToTable("PendingActions");
        b.HasKey(p => p.Id);
        b.Property(p => p.ActionType).HasMaxLength(64).IsRequired();
        b.Property(p => p.PayloadJson).IsRequired();
        b.Property(p => p.Summary).HasMaxLength(1000).IsRequired();
        b.Property(p => p.Status).HasConversion<string>().HasMaxLength(32).IsRequired();

        // User cascade + Conversation cascade on the same user would create multiple cascade paths in
        // SQL Server, so the conversation link is Restrict.
        b.HasOne(p => p.User)
            .WithMany()
            .HasForeignKey(p => p.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        b.HasOne(p => p.Conversation)
            .WithMany()
            .HasForeignKey(p => p.ConversationId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(p => new { p.UserId, p.Status });
    }
}
