using System;

namespace SmartCertify.Application.DTOs;


public class AiHealthDto
{
   public bool Reachable { get; set; } 
   public string BaseUrl { get; set; } = string.Empty;
    public string ChatModel { get; set; } = string.Empty;
    public bool ChatModelInstalled { get; set; }
    public string EmbedModel { get; set; } = string.Empty;
    public bool EmbedModelInstalled { get; set; }
    public string? Error { get; set; }
}

public class StudyDocumentDto
{
    public int Id { get; set; }
    public string FileName { get; set; } = string.Empty;
    public int PageCount { get; set; }
    public string Status { get; set; } = string.Empty;
    public string? StatusMessage { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public RoadmapDto? Roadmap { get; set; }   // filled only by GET /api/study-materials/{id} once Status is "Completed"
}

public class RoadmapDto
{
    public string Title { get; set; } = string.Empty;
    public string Overview { get; set; } = string.Empty;
    public List<RoadmapModuleDto> Modules { get; set; } = new();
    public List<FrequentQuestionDto> FrequentlyAskedQuestions { get; set; } = new();
}

public class RoadmapModuleDto
{
    public int Order { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public double EstimatedHours { get; set; }
    public List<RoadmapTopicDto> Topics { get; set; } = new();
}

public class RoadmapTopicDto
{
    public string Name { get; set; } = string.Empty;
    public List<string> Objectives { get; set; } = new();
    public int Emphasis { get; set; }                       // how many chunks talk about this topic
    public List<int> SourcePages { get; set; } = new();
    public List<GeneratedQuestionDto> Questions { get; set; } = new();
}

public class GeneratedQuestionDto
{
    public string Question { get; set; } = string.Empty;
    public string Type { get; set; } = "mcq";               // "mcq" | "short"
    public List<string> Choices { get; set; } = new();
    public string Answer { get; set; } = string.Empty;
    public string Explanation { get; set; } = string.Empty;
    public string Difficulty { get; set; } = "medium";      // easy | medium | hard
    public string Importance { get; set; } = "medium";      // high | medium | low (exam likelihood)
    public List<int> SourcePages { get; set; } = new();
}

public class FrequentQuestionDto
{
    public string ModuleTitle { get; set; } = string.Empty;
    public string TopicName { get; set; } = string.Empty;
    public int TopicEmphasis { get; set; }
    public GeneratedQuestionDto Question { get; set; } = new();
}

public class CursorPage<T>
{
  public List<T> Items{get; set;}=new();
  public int? NextCursor {get; set;}
  public bool HasMore {get; set;}
}

// pagination offset version (for less data like admin pane-> questions/courses)
public class PagedResult<T>
{
    public List<T> Items { get; set; } = new();
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int TotalCount { get; set; }
    public int TotalPages => (int)Math.Ceiling(TotalCount / (double)PageSize);

    //public byte[]? RowVersion { get; set; }
}