using System;
using Microsoft.EntityFrameworkCore;   // FirstOrDefaultAsync, ToListAsync
using SmartCertify.Application.Interfaces;
using SmartCertify.Domain.Models;

namespace SmartCertify.Infrastructure;

public class StudyDocumentRepository (SmartCertifyContext context) : IStudyDocumentRepository
{
    public async Task<StudyDocument> AddAsync(StudyDocument document, CancellationToken ct)
    {
        // chunks are saved too (they're in document.Chunks)
        context.StudyDocuments.Add(document);
        await context.SaveChangesAsync(ct);
        return document;
    }

    public Task<StudyDocument?> GetByIdAsync(int documentId, CancellationToken ct)
    {
        var document=context.StudyDocuments.FirstOrDefaultAsync(d=>d.StudyDocumentId==documentId,ct);
        return document;
    }

    public Task<List<StudyDocument>> GetByUserAsync(Guid userId, CancellationToken ct)
    {
        var documents=context.StudyDocuments
        .AsNoTracking()                       // read-only list → faster
        .Where(d=>d.UserId==userId)
        .OrderByDescending(d=>d.CreatedAt)
        .ToListAsync(ct);
        return documents;
    }

    // All chunks of one document, in reading order.
    // Tracked (no AsNoTracking) on purpose: the pipeline sets chunk.Embedding and then calls SaveChangesAsync.
    public Task<List<DocumentChunk>> GetChunksAsync(int documentId,CancellationToken ct)
    {
        return context.DocumentChunks
        .Where(c=>c.StudyDocumentId==documentId)
        .OrderBy(c=>c.ChunkIndex)
        .ToListAsync(ct);
    }

    public Task SaveChangesAsync(CancellationToken ct) => context.SaveChangesAsync(ct);

    // Documents the app was working on when it stopped: the worker puts them back in the queue at startup
    public Task<List<int>> GetUnfinishedIdsAsync(CancellationToken ct)
    {
        return context.StudyDocuments
        .Where(d => d.Status == StudyDocumentStatus.Queued || d.Status == StudyDocumentStatus.Processing)
        .OrderBy(d => d.CreatedAt)
        .Select(d => d.StudyDocumentId)
        .ToListAsync(ct);
    }
   
   // keyset-Pagination
   public Task<List<StudyDocument>> GetByUserAsync(Guid userId,int? cursor, int take,CancellationToken ct)
    {
        var query=context.StudyDocuments.Where(d=>d.UserId==userId);

        if (cursor is int lastId)
        query = query.Where(d => d.StudyDocumentId < lastId); 

        return query
        .OrderByDescending(d=>d.StudyDocumentId)
        .Take(take)
        .ToListAsync(ct);
    }

    // The database deletes the document's chunks too (ON DELETE CASCADE)
    public async Task DeleteAsync(StudyDocument document, CancellationToken ct)
    {
        context.StudyDocuments.Remove(document);
        await context.SaveChangesAsync(ct);
    }


}
