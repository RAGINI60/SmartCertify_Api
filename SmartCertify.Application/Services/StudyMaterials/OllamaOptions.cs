using System;

namespace SmartCertify.Application.Services;

public class OllamaOptions
{
 public const string SectionName = "Ollama";

    public string BaseUrl { get; set; } = "http://localhost:11434";
    public string ChatModel { get; set; } = "llama3.1:8b";
    public string EmbedModel { get; set; } = "nomic-embed-text";
    public int ContextWindow { get; set; } = 8192;       // tokens the model can "see" per request
    public double Temperature { get; set; } = 0.2;       // low = consistent, factual
    public int RequestTimeoutMinutes { get; set; } = 10; // local models can be slow on CPU
    // nomic-embed-text is trained with these prefixes; they noticeably improve search quality
    public string DocumentPrefix { get; set; } = "search_document: ";
    public string QueryPrefix { get; set; } = "search_query: ";
}
