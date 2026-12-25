namespace SmartCertify.Domain.Models;

/// Values stored in Exams.Status (the column's default is already "In Progress").
public static class ExamStatus
{
    public const string InProgress = "In Progress";
    public const string Completed = "Completed";
}