using Microsoft.EntityFrameworkCore;
using SmartCertify.Domain.Models;

namespace SmartCertify.Infrastructure;

// "partial" = this is an extra piece of the SAME SmartCertifyContext class.
// It lives in its own file so EF Core Power Tools can't overwrite it if the context is re-scaffolded.
public partial class SmartCertifyContext
{
    public virtual DbSet<StudyDocument> StudyDocuments { get; set; } = null!;
    public virtual DbSet<DocumentChunk> DocumentChunks { get; set; } = null!;

    // SmartCertifyContext.cs already calls OnModelCreatingPartial(modelBuilder) at the end of OnModelCreating.
    partial void OnModelCreatingPartial(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<StudyDocument>(entity =>
        {
            entity.ToTable("StudyDocuments");
            entity.HasKey(e => e.StudyDocumentId);
            entity.Property(e => e.FileName).IsRequired().HasMaxLength(260);
            entity.Property(e => e.Status).HasConversion<string>().HasMaxLength(20); // stored as "Queued", not 0
            entity.Property(e => e.StatusMessage).HasMaxLength(1000);
            entity.HasIndex(e => e.UserId);

            // Each document belongs to a user; deleting the user deletes their documents
            entity.HasOne<User>()
                  .WithMany()
                  .HasForeignKey(e => e.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DocumentChunk>(entity =>
        {
            entity.ToTable("DocumentChunks");
            entity.HasKey(e => e.DocumentChunkId);
            entity.Property(e => e.Text).IsRequired();
            entity.HasIndex(e => new { e.StudyDocumentId, e.ChunkIndex });

            // Deleting a document deletes its chunks
            entity.HasOne(e => e.StudyDocument)
                  .WithMany(d => d.Chunks)
                  .HasForeignKey(e => e.StudyDocumentId)
                  .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
