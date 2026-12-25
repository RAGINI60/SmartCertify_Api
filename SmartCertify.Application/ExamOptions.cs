using System;

namespace SmartCertify.Application;

public class ExamOptions
{
  public const string SectionName = "Exams";
    public int QuestionsPerExam { get; set; } = 10;   // uses fewer if the course has fewer
    public int SecondsPerQuestion { get; set; } = 90; // time limit = questions × this
    public int GraceSeconds { get; set; } = 30;       // allows for network delay on the last save
    public int PassPercent { get; set; } = 70;
}
