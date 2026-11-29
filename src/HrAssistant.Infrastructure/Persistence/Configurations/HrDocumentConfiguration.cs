using HrAssistant.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HrAssistant.Infrastructure.Persistence.Configurations;

public class HrDocumentConfiguration : IEntityTypeConfiguration<HrDocument>
{
    public void Configure(EntityTypeBuilder<HrDocument> b)
    {
        b.ToTable("HrDocuments");
        b.HasKey(d => d.Id);
        b.Property(d => d.Name).HasMaxLength(200).IsRequired();
        b.Property(d => d.Category).HasConversion<string>().HasMaxLength(32).IsRequired();
        b.Property(d => d.ConfidentialityLevel).HasConversion<string>().HasMaxLength(32).IsRequired();
        b.Property(d => d.AllowedRoles).HasMaxLength(128).IsRequired();
        b.Property(d => d.FileName).HasMaxLength(260).IsRequired();
        b.Property(d => d.ContentType).HasMaxLength(128).IsRequired();
        b.Property(d => d.StoragePath).HasMaxLength(512).IsRequired();
        b.Property(d => d.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        b.Property(d => d.ErrorMessage).HasMaxLength(2000);

        b.HasOne(d => d.UploadedBy)
            .WithMany()
            .HasForeignKey(d => d.UploadedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(d => d.Status);
    }
}

public class DocumentChunkConfiguration : IEntityTypeConfiguration<DocumentChunk>
{
    public void Configure(EntityTypeBuilder<DocumentChunk> b)
    {
        b.ToTable("DocumentChunks");
        b.HasKey(c => c.Id);
        b.Property(c => c.Text).IsRequired();   // nvarchar(max)

        b.HasOne(c => c.Document)
            .WithMany(d => d.Chunks)
            .HasForeignKey(c => c.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);

        b.HasIndex(c => new { c.DocumentId, c.ChunkIndex }).IsUnique();
    }
}
