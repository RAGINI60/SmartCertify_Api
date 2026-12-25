using System;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Options;
using SmartCertify.Application.DTOs;
using SmartCertify.Application.Interfaces;
using SmartCertify.Domain.Models;
using static SmartCertify.Application.Exceptions.AppExceptions;

namespace SmartCertify.Application.Services;

public class StudyMaterialService(IPdfTextExtractor pdfExtractor,IOptions<StudyMaterialsOptions> options,IStudyDocumentRepository repository,IStudyProcessingQueue queue) : IStudyMaterialService
{
    public async Task<List<StudyDocumentDto>> GetDocumentsAsync(Guid userId, CancellationToken ct)
        => (await repository.GetByUserAsync(userId, ct)).Select(ToDto).ToList();

    public async Task<StudyDocumentDto?> GetDocumentAsync(Guid userId, int documentId, CancellationToken ct)
    {
        var document = await repository.GetByIdAsync(documentId, ct);
        if (document is null || document.UserId != userId) return null;

        var dto = ToDto(document);
        if (!string.IsNullOrEmpty(document.RoadmapJson))
            dto.Roadmap = JsonSerializer.Deserialize<RoadmapDto>(document.RoadmapJson, StudyRoadmapGenerator.JsonOptions);
        return dto;
    }

    // Puts a Failed document back in the queue. Embeddings already saved are kept, so it continues where it stopped.
    public async Task<StudyDocumentDto?> RetryAsync(Guid userId, int documentId, CancellationToken ct)
    {
        var document = await repository.GetByIdAsync(documentId, ct);
        if (document is null || document.UserId != userId) return null;
        if (document.Status != StudyDocumentStatus.Failed)
            throw new BadRequestException($"Only failed documents can be retried (this one is {document.Status}).");

        document.Status = StudyDocumentStatus.Queued;
        document.StatusMessage = "Waiting to be processed (retry)...";
        await repository.SaveChangesAsync(ct);
        await queue.EnqueueAsync(document.StudyDocumentId, ct);
        return ToDto(document);
    }
    // Deletes a document and its chunks. Not while the worker is using it.
    public async Task<bool> DeleteAsync(Guid userId, int documentId, CancellationToken ct)
    {
        var document = await repository.GetByIdAsync(documentId, ct);
        if (document is null || document.UserId != userId) return false;
        if (document.Status is StudyDocumentStatus.Queued or StudyDocumentStatus.Processing)
            throw new BadRequestException("This document is still being processed. Wait until it finishes or fails, then delete it.");

        await repository.DeleteAsync(document, ct);
        return true;
    }

    public async Task<StudyDocumentDto> UploadAsync(Guid userId, string fileName, Stream pdfStream, CancellationToken ct)
    {
        IReadOnlyList<PdfPageText> pages;
        try
        {
            pages=pdfExtractor.ExtractPages(pdfStream);
        }
        catch (Exception ex)
        {
            // BadRequestException → controller returns 400 (InvalidOperationException would become a 500)
            throw new BadRequestException($"The file could not be read as a PDF: {ex.Message}");
        }

        var chunks = TextChunker.Chunk(pages, options.Value.ChunkSizeWords, options.Value.ChunkOverlapWords);
        if (chunks.Count == 0)
        {
            throw new BadRequestException("The PDF file is empty or contains no extractable text. Scanned PDFs (photos of pages) need OCR first.");
        }

        // Build the ENTITY (the database row), not the DTO.
        // StudyDocumentId is left empty: SQL Server assigns it when we save.
        var document = new StudyDocument
        {
            UserId = userId,                          // WHO uploaded it
            FileName = Path.GetFileName(fileName),
            PageCount = pages.Count,
            Status = StudyDocumentStatus.Queued,
            StatusMessage = "Waiting to be processed...",
            Chunks = chunks
        };

        //save document + chunks → SQL gives it an ID (EF copies it into document.StudyDocumentId)
        await repository.AddAsync(document,ct);
        // put the new ID in line for the background worker
        await queue.EnqueueAsync(document.StudyDocumentId,ct);
        //convert ENTITY → DTO and return it to the controller
        return ToDto(document);
    }

    // ENTITY → DTO (only the fields Angular needs)
    private static StudyDocumentDto ToDto(StudyDocument d) => new()
    {
        Id = d.StudyDocumentId,
        FileName = d.FileName,
        PageCount = d.PageCount,
        Status = d.Status.ToString(),     // enum → "Queued"
        StatusMessage = d.StatusMessage,
        CreatedAt = d.CreatedAt,
        CompletedAt = d.CompletedAt
    };

    public async Task<CursorPage<StudyDocumentDto>> GetDocumentsAsync(Guid userId,int? cursor,int pageSize,CancellationToken ct)
    {
        pageSize=Math.Clamp(pageSize,1,50);
        var rows=await repository.GetByUserAsync(userId,cursor,pageSize+1,ct);
        var hasMore=rows.Count > pageSize;
        var page=rows.Take(pageSize).ToList();

        return new CursorPage<StudyDocumentDto>
        {
            Items = page.Select(ToDto).ToList(),
            HasMore=hasMore,
            NextCursor= hasMore ? page[^1].StudyDocumentId :null
        };

    }
   
    
}
