using System;

namespace SmartCertify.Domain.Models;

public class DocumentChunk
{
 public int DocumentChunkId { get; set; }
    public int StudyDocumentId { get; set; }
    public int ChunkIndex { get; set; }      // position in the document (0, 1, 2…)
    public int PageStart { get; set; }       // first page this chunk covers
    public int PageEnd { get; set; }         // last page this chunk covers
    public string Text { get; set; } = string.Empty;
    public byte[]? Embedding { get; set; }   // 768 floats stored as bytes; null until embedded

    public StudyDocument StudyDocument { get; set; } = null!;
}
