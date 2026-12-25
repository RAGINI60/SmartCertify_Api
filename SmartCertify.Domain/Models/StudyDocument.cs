using System;
using System.ComponentModel.DataAnnotations;

namespace SmartCertify.Domain.Models;

public class StudyDocument
{
   public int StudyDocumentId { get; set; }
    public Guid UserId { get; set; }                 // owner (Users.Id)
    public string FileName { get; set; } = string.Empty;
    public int PageCount { get; set; }
    public StudyDocumentStatus Status { get; set; } = StudyDocumentStatus.Queued;
    public string? StatusMessage { get; set; }       // progress text or error message
    public string? RoadmapJson { get; set; }         // final result, stored as JSON
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }

    public ICollection<DocumentChunk> Chunks { get; set; } = new List<DocumentChunk>();


    // [Timestamp]
    // public byte[] RowVersion { get; set; } = null!;

}



