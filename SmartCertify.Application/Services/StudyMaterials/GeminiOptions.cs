using System;

namespace SmartCertify.Application;

public class GeminiOptions
{
 
 public const string SectionName="Gemini";

 public string BaseUrl {get; set;}= "https://generativelanguage.googleapis.com/v1beta/";
 public string ApiKey {get; set;}="";
public string ChatModel { get; set; } = "gemini-2.5-flash";

public string EmbedModel { get; set; } = "gemini-embedding-001";


 public int EmbedDimensions { get; set; } = 768;        // same size as nomic-embed-text, fits your DocumentChunk
// Gemini 3.x models: Google recommends keeping 1.0 - lower values can make them loop and run very long
public double Temperature { get; set; } = 1.0;
// How hard the model "thinks" before answering: "minimal" | "low" | "medium" | "high". Empty = model default (high).
// Our tasks are extraction/formatting, so "low" is enough and much faster.
// Gemini 2.x models don't support this setting - set it to "" if you switch ChatModel to gemini-2.5-*.
public string ThinkingLevel { get; set; } = "low";
public int RequestTimeoutMinutes { get; set; } = 5;
public int MaxRetries { get; set; } = 5;               // retries on rate limit (429), server busy (500/503) and timeouts
// Chat calls are spaced out to stay under this (free tier is only a few per minute). 0 = no limit (paid tier).
// Check your real limit in Google AI Studio → "Rate limits", and set this a little below it.
public int MaxRequestsPerMinute { get; set; } = 5;


}
