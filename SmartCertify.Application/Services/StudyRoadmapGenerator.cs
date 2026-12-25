using System;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmartCertify.Application.DTOs;
using SmartCertify.Application.Interfaces;
using SmartCertify.Domain.Models;

namespace SmartCertify.Application.Services;

public class StudyRoadmapGenerator(IStudyDocumentRepository repository,    IOptions<StudyMaterialsOptions> options, IChatLlmService llm,ILogger<StudyRoadmapGenerator> logger,IEmbeddingService embedding)
    : IStudyRoadmapGenerator
{
// Used to save the roadmap as JSON (and later by StudyMaterialService to read it back)
internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

private readonly StudyMaterialsOptions _opt = options.Value;

 public async Task ProcessAsync(int documentId,CancellationToken ct)
{

        var document=await repository.GetByIdAsync(documentId,ct);
        if (document is null || document.Status == StudyDocumentStatus.Completed) return;
        try
        {
            document.Status=StudyDocumentStatus.Processing;
            var chunks=await repository.GetChunksAsync(documentId,ct);

            // 1. Embeddings (saved after each batch, so a restart resumes where it stopped)
            await EmbedMissingChunksAsync(document,chunks,ct);
            var vectors = chunks.Select(c => (Chunk: c, Vector: VectorMath.ToFloats(c.Embedding!))).ToList();
            
            // 2. MAP: topics from each group of chunks
            var topics = await ExtractedTopicsAsync(document, chunks, ct);

            // 3. Reduce : one ordered roadmap
            await SetProgressAsync(document,"Building the study roadmap...",ct);
            var roadmap=await llm.GenerateJsonAsync<RoadmapDto>(
            StudyPrompts.System, StudyPrompts.RoadmapPlan(FormatTopics(topics)), StudyPrompts.RoadmapSchema(), ct);
            NormalizeRoadmap(roadmap);

            // 4. RAG: grounded questions per topic
           await GenerateQuestionsAsync(document,roadmap,vectors,ct);

            // 5. "Frequently asked" ranking
            roadmap.FrequentlyAskedQuestions = BuildFrequentQuestions(roadmap);

            // 6. Save the result and mark the document as finished
            document.RoadmapJson = JsonSerializer.Serialize(roadmap, JsonOptions);
            document.Status = StudyDocumentStatus.Completed;
            document.StatusMessage = "Roadmap ready.";
            document.CompletedAt = DateTime.UtcNow;
            await repository.SaveChangesAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw; // the app is shutting down: leave it as Processing so the worker resumes it on next start
        }
         catch (Exception ex)
        {
            logger.LogError(ex, "Roadmap generation failed for study document {DocumentId}", documentId);
            document.Status = StudyDocumentStatus.Failed;
            document.StatusMessage = Describe(ex);
            await repository.SaveChangesAsync(CancellationToken.None);
        }
    }
        private async Task GenerateQuestionsAsync(StudyDocument document,RoadmapDto roadmap,
        List<(DocumentChunk Chunk,float[] Vector)> vectors,CancellationToken ct)
    {
        var topics=roadmap.Modules.SelectMany(m=>m.Topics).Take(_opt.MaxTopicsForQuestions).ToList();

        for(int i = 0; i < topics.Count; i++)
        {
            var topic=topics[i];
            await SetProgressAsync(document, $"Writing questions ({i + 1}/{topics.Count}): {topic.Name}", ct);

            // RETRIEVE: find the chunks closest in meaning to this topic
            var query=await embedding.EmbedQueryAsync($"{topic.Name}.{string.Join(". ",topic.Objectives)}",ct);

            var ranked=VectorMath.Rank(query,vectors);
            // Emphasis = how many chunks are about this topic (used to rank "frequently asked")
            topic.Emphasis = ranked.Count(r => r.Score >= _opt.EmphasisSimilarityThreshold);

            var best=ranked.Take(_opt.RetrievalTopK).Select(r=>r.Chunk).OrderBy(c=>c.ChunkIndex).ToList();

            topic.SourcePages = best.SelectMany(StudyPrompts.PagesOf).Distinct().OrderBy(p => p).ToList();

            var result=await llm.GenerateJsonAsync<QuestionSetResult>(
                StudyPrompts.System,
                StudyPrompts.Questions(topic.Name, topic.Objectives, StudyPrompts.FormatExcerpt(best), _opt.QuestionsPerTopic),
                StudyPrompts.QuestionSchema(), ct);

            topic.Questions = (result.Questions ?? new())
                .Where(q => !string.IsNullOrWhiteSpace(q.Question))
                .Take(_opt.QuestionsPerTopic)
                .ToList();

            foreach (var q in topic.Questions)
            {
                q.Choices ??= new();
                if (q.Type == "mcq" && q.Choices.Count < 2) q.Type = "short";
                // Keep only pages that really were in the retrieved chunks (models sometimes invent page numbers)
                var pages = (q.SourcePages ?? new()).Where(topic.SourcePages.Contains).Distinct().ToList();
                q.SourcePages = pages.Count > 0 ? pages : topic.SourcePages;
            }          
        }
    }

    private List<FrequentQuestionDto> BuildFrequentQuestions(RoadmapDto roadmap)
    {
        static int ImportantRank(string? value)=>value?.ToLowerInvariant() switch
        {
            "high"=>3,
            "medium"=>2,
            _=>1
        };

        return roadmap.
        Modules.SelectMany(m=>m.Topics.Select(t=>(Module:m,Topic:t)))
        .SelectMany(x=>x.Topic.Questions
        .OrderByDescending(q=>ImportantRank(q.Importance))
        .Take(2)
        .Select(q=>new FrequentQuestionDto
        {
            ModuleTitle = x.Module.Title,
            TopicName=x.Topic.Name,
            TopicEmphasis=x.Topic.Emphasis,
            Question=q
        }))

        .OrderByDescending(f=>ImportantRank(f.Question.Importance))
        .ThenByDescending(f=>f.TopicEmphasis)
        .Take(_opt.FrequentQuestionCount)
        .ToList();
        
    }


    /// Turns an exception into a short message the user sees in StatusMessage.
    private static string Describe(Exception ex)
    {
        var message = ex switch
        {
            HttpRequestException { StatusCode: null } =>
                "Could not reach the AI server. For Ollama: make sure it is installed and running. For Gemini: check the internet connection. Then retry.",
            HttpRequestException http => http.Message,          // e.g. "model not found, try pulling it first"
            TaskCanceledException => "The AI server took too long to respond, even after retrying. For Gemini: increase Gemini:RequestTimeoutMinutes or lower Gemini:ThinkingLevel. For Ollama: try a smaller model. Then retry.",
            _ => ex.Message
        };
        return message.Length > 1000 ? message[..1000] : message;
    }

    /// Small models sometimes return nulls/empty items – clean up before using the roadmap.
    private static void NormalizeRoadmap(RoadmapDto roadmap)
    {
        if (string.IsNullOrWhiteSpace(roadmap.Title)) roadmap.Title = "Study roadmap";
        roadmap.Overview ??= string.Empty;
        roadmap.Modules = (roadmap.Modules ?? new()).Where(m => m.Topics is { Count: > 0 }).ToList();

        for (int i = 0; i < roadmap.Modules.Count; i++)
        {
            var module = roadmap.Modules[i];
            module.Order = i + 1;
            module.Topics = module.Topics.Where(t => !string.IsNullOrWhiteSpace(t.Name)).ToList();
            foreach (var topic in module.Topics)
            {
                topic.Objectives ??= new();
                topic.Questions = new();
                topic.SourcePages = new();
            }
        }

        if (roadmap.Modules.Count == 0)
            throw new InvalidOperationException("The AI model returned an empty roadmap.");
    }

    // Merges same-named topics so the reduce prompt stays short.
    private static string FormatTopics(List<ExtractedTopic> topics)
    {
        var merged = new List<(string Name, HashSet<string> Subtopics)>();
        var indexByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var topic in topics)
        {
            var name = topic.Name.Trim();
            if (!indexByName.TryGetValue(name, out var index))
            {
                index = merged.Count;
                indexByName[name] = index;
                merged.Add((name, new HashSet<string>(StringComparer.OrdinalIgnoreCase)));
            }
            foreach (var sub in topic.Subtopics ?? new())
                if (!string.IsNullOrWhiteSpace(sub)) merged[index].Subtopics.Add(sub.Trim());
        }

        return string.Join("\n", merged.Take(150).Select(m =>
            m.Subtopics.Count == 0 ? $"- {m.Name}" : $"- {m.Name}: {string.Join("; ", m.Subtopics.Take(8))}"));
    }

private async Task EmbedMissingChunksAsync(StudyDocument document,List<DocumentChunk> chunks,CancellationToken ct)
    {
     
     var pending = chunks.Where(c=>c.Embedding is null).ToList();
     for(int i = 0; i < pending.Count; i += _opt.EmbeddingBatchSize)
        {
            var batch=pending.Skip(i).Take(_opt.EmbeddingBatchSize).ToList();
            var vectors=await embedding.EmbedDocumentsAsync(batch.Select(c=>c.Text).ToList(),ct);
            for(int j=0;j<batch.Count;j++)
            batch[j].Embedding=VectorMath.ToBytes(vectors[j]);

            await SetProgressAsync(document,$"Creating embeddings ({Math.Min(i + batch.Count, pending.Count)}/{pending.Count} chunks)...", ct);

        }
    }

    private async Task<List<ExtractedTopic>> ExtractedTopicsAsync(StudyDocument document,List<DocumentChunk> chunks,CancellationToken ct)
    {   // we are make group to semd these to llm to reduce cost and overhead
        var groups=chunks.Chunk(_opt.ChunksPerTopicExtraction).ToList();

        var all=new List<ExtractedTopic>();

        for(int i = 0; i < groups.Count; i++)
        {
            await SetProgressAsync(document, $"Finding topics (part {i + 1}/{groups.Count})...", ct);
            var result=await llm.GenerateJsonAsync<TopicExtractionResult>(
                StudyPrompts.System,StudyPrompts.TopicExtraction(StudyPrompts.FormatExcerpt(groups[i])),
                StudyPrompts.TopicSchema(),ct);
            all.AddRange((result.Topics ?? new()).Where(t => !string.IsNullOrWhiteSpace(t.Name)));
            
        }
         if (all.Count == 0)
            throw new InvalidOperationException("The AI model could not find any topics in this document.");
        return all;
        
    }

    private Task SetProgressAsync(StudyDocument document, string message, CancellationToken ct)
    {
        document.StatusMessage = message;
        return repository.SaveChangesAsync(ct);
    }
}