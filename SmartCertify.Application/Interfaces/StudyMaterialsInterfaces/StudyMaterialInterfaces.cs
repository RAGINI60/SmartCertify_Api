using System;
using System.Text.Json.Nodes;          // JsonObject (used by IChatLlmService)
using SmartCertify.Application.DTOs;
using SmartCertify.Domain.Models;

namespace SmartCertify.Application.Interfaces;

public record PdfPageText(int PageNumber, string Text);

/// Reads text out of a PDF. Implemented with PdfPig in Infrastructure.
public interface IPdfTextExtractor
{
    IReadOnlyList<PdfPageText> ExtractPages(Stream pdfStream);
}

/// Turns text into vectors. Implemented by OllamaClient.
public interface IEmbeddingService
{
    Task<float[][]> EmbedDocumentsAsync(IReadOnlyList<string> texts, CancellationToken ct);
    Task<float[]> EmbedQueryAsync(string text, CancellationToken ct);
}

public interface IAiHealthService
{
    Task<AiHealthDto> CheckAsync(CancellationToken ct);
}

public interface IStudyMaterialService
{
    Task<StudyDocumentDto> UploadAsync(Guid userId, string fileName, Stream pdfStream, CancellationToken ct);
    Task<StudyDocumentDto?> GetDocumentAsync(Guid userId, int documentId, CancellationToken ct);   // null = not found
    Task<List<StudyDocumentDto>> GetDocumentsAsync(Guid userId, CancellationToken ct);
    Task<StudyDocumentDto?> RetryAsync(Guid userId, int documentId, CancellationToken ct);         // null = not found 
    Task<CursorPage<StudyDocumentDto>> GetDocumentsAsync(Guid userId, int? cursor, int pageSize, CancellationToken ct);
    Task<bool> DeleteAsync(Guid userId, int documentId, CancellationToken ct);                       // false = not found

}

public interface IStudyDocumentRepository
{
    Task<StudyDocument> AddAsync(StudyDocument document, CancellationToken ct);
    Task<StudyDocument?> GetByIdAsync(int documentId,CancellationToken ct);
    Task<List<StudyDocument>> GetByUserAsync(Guid userId, CancellationToken ct);
    
    Task<List<StudyDocument>> GetByUserAsync(Guid userId, int? cursor, int take, CancellationToken ct);

    Task SaveChangesAsync(CancellationToken ct);
    Task<List<DocumentChunk>> GetChunksAsync(int documentId,CancellationToken ct);   // the CHUNKS of one document
    Task<List<int>> GetUnfinishedIdsAsync(CancellationToken ct);   // Queued/Processing docs to resume after a restart
    Task DeleteAsync(StudyDocument document, CancellationToken ct);
}

/// A waiting line of document IDs: the upload puts IDs in, the background worker takes them out.
public interface IStudyProcessingQueue
{

 ValueTask EnqueueAsync(int documentId,CancellationToken ct=default);

 // But IAsyncEnumerable<int> allows you to retrieve items asynchronously, potentially waiting until new items become available.
 IAsyncEnumerable<int> ReadAllAsync(CancellationToken ct=default);
    
}

/// The slow AI pipeline (runs in the background worker).
public interface IStudyRoadmapGenerator
{
    Task ProcessAsync(int documentId, CancellationToken ct);
}

/// Turns a finished roadmap into a downloadable PDF study guide. Implemented with QuestPDF in Infrastructure.
public interface IRoadmapPdfExporter
{
    byte[] Export(RoadmapDto roadmap, string sourceFileName);
}

/// Asks the chat model and forces a JSON answer matching jsonSchema. Implemented by OllamaClient.
public interface IChatLlmService
{
    Task<T> GenerateJsonAsync<T>(string systemPrompt, string userPrompt, JsonObject jsonSchema, CancellationToken ct);
}



