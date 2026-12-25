using System;

namespace SmartCertify.Application.Services;

public class StudyMaterialsOptions
{
 public const string SectionName = "StudyMaterials";

    public int MaxUploadMb { get; set; } = 20;
    public int ChunkSizeWords { get; set; } = 350;          // words per chunk
    public int ChunkOverlapWords { get; set; } = 50;        // overlap so sentences aren't cut in half
    public int EmbeddingBatchSize { get; set; } = 16;       // chunks per embedding request
    public int ChunksPerTopicExtraction { get; set; } = 6;  // chunks per "map" LLM call
    public int MaxTopicsForQuestions { get; set; } = 20;    // limits total LLM calls
    public int QuestionsPerTopic { get; set; } = 4;
    public int RetrievalTopK { get; set; } = 4;             // chunks given to the LLM per RAG call
    public double EmphasisSimilarityThreshold { get; set; } = 0.6;
    public int FrequentQuestionCount { get; set; } = 10;
}
