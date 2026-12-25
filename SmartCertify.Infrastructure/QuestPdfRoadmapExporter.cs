using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SmartCertify.Application.DTOs;
using SmartCertify.Application.Interfaces;

namespace SmartCertify.Infrastructure;

/// Builds a printable study guide from a finished roadmap:
/// overview → plan at a glance → most likely exam questions → modules/topics/questions → answer key.
public class QuestPdfRoadmapExporter : IRoadmapPdfExporter
{
    private static readonly string Accent = Colors.Blue.Darken2;
    private static readonly string Muted = Colors.Grey.Darken1;

    public byte[] Export(RoadmapDto roadmap, string sourceFileName)
    {
        // Number every question once (Q1, Q2...) so the "most likely" list and the answer key can point to them.
        // Keyed by text: the FAQ list holds copies of the questions, not the same objects.
        var allQuestions = roadmap.Modules.SelectMany(m => m.Topics).SelectMany(t => t.Questions).ToList();
        var numberByText = new Dictionary<string, int>();
        for (int i = 0; i < allQuestions.Count; i++)
            numberByText.TryAdd(S(allQuestions[i].Question), i + 1);

        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(40);
            page.DefaultTextStyle(t => t.FontSize(10.5f).LineHeight(1.3f));

            page.Content().Column(col =>
            {
                col.Spacing(2);

                // ----- Title + overview -----
                col.Item().Text(S(roadmap.Title)).FontSize(22).Bold().FontColor(Accent);
                col.Item().Text($"Study roadmap generated from {sourceFileName} · {DateTime.Now:dd MMM yyyy}")
                    .FontSize(9).FontColor(Muted);
                col.Item().PaddingVertical(8).LineHorizontal(1).LineColor(Colors.Grey.Lighten2);
                if (!string.IsNullOrWhiteSpace(roadmap.Overview))
                    col.Item().Text(roadmap.Overview);

                // ----- Plan at a glance -----
                SectionTitle(col, "Plan at a glance");
                col.Item().Table(table =>
                {
                    table.ColumnsDefinition(c =>
                    {
                        c.ConstantColumn(28);
                        c.RelativeColumn();
                        c.ConstantColumn(50);
                        c.ConstantColumn(55);
                    });
                    table.Header(h =>
                    {
                        HeaderCell(h.Cell()).Text("#");
                        HeaderCell(h.Cell()).Text("Module");
                        HeaderCell(h.Cell()).AlignRight().Text("Topics");
                        HeaderCell(h.Cell()).AlignRight().Text("Hours");
                    });
                    foreach (var m in roadmap.Modules)
                    {
                        BodyCell(table.Cell()).Text(m.Order.ToString());
                        BodyCell(table.Cell()).Text(S(m.Title));
                        BodyCell(table.Cell()).AlignRight().Text(m.Topics.Count.ToString());
                        BodyCell(table.Cell()).AlignRight().Text($"{m.EstimatedHours:0.#}");
                    }
                    table.Cell().ColumnSpan(3).PaddingTop(4).AlignRight().Text("Total").Bold();
                    table.Cell().PaddingTop(4).AlignRight().Text($"{roadmap.Modules.Sum(m => m.EstimatedHours):0.#}").Bold();
                });

                // ----- Most likely exam questions -----
                if (roadmap.FrequentlyAskedQuestions.Count > 0)
                {
                    SectionTitle(col, "Most likely exam questions");
                    col.Item().Text("Start your revision here. Answers are in the answer key at the end.")
                        .FontSize(9).FontColor(Muted);
                    foreach (var f in roadmap.FrequentlyAskedQuestions)
                    {
                        var text = S(f.Question?.Question);
                        var label = numberByText.TryGetValue(text, out var n) ? $"Q{n}" : "•";
                        col.Item().PaddingTop(3).Row(r =>
                        {
                            r.ConstantItem(34).Text(label).Bold();
                            r.RelativeItem().Text(t =>
                            {
                                t.Span(text);
                                t.Span($"  ({S(f.TopicName)} · {S(f.Question?.Importance)} importance)").FontSize(8.5f).FontColor(Muted);
                            });
                        });
                    }
                }

                // ----- Modules → topics → objectives + practice questions -----
                foreach (var module in roadmap.Modules)
                {
                    col.Item().PaddingTop(18).Text($"Module {module.Order}: {S(module.Title)}").FontSize(15).Bold().FontColor(Accent);
                    col.Item().Text($"Estimated study time: {module.EstimatedHours:0.#} hours").FontSize(9).FontColor(Muted);
                    if (!string.IsNullOrWhiteSpace(module.Description))
                        col.Item().PaddingTop(4).Text(module.Description);

                    foreach (var topic in module.Topics)
                    {
                        col.Item().PaddingTop(10).Text(S(topic.Name)).FontSize(12.5f).SemiBold();
                        if (topic.SourcePages.Count > 0)
                            col.Item().Text($"Source pages: {string.Join(", ", topic.SourcePages)}").FontSize(9).Italic().FontColor(Muted);

                        if (topic.Objectives.Count > 0)
                        {
                            col.Item().PaddingTop(4).Text("You should be able to:").SemiBold();
                            foreach (var objective in topic.Objectives)
                                Bullet(col, S(objective));
                        }

                        if (topic.Questions.Count > 0)
                        {
                            col.Item().PaddingTop(6).Text("Practice questions").SemiBold();
                            foreach (var q in topic.Questions)
                            {
                                var number = numberByText.TryGetValue(S(q.Question), out var qn) ? qn : 0;
                                // ShowEntire: never split one question (and its choices) across two pages
                                col.Item().PaddingTop(4).ShowEntire().Column(qc =>
                                {
                                    qc.Item().Text(t =>
                                    {
                                        t.Span($"Q{number}. ").Bold();
                                        t.Span(S(q.Question));
                                        t.Span($"  [{S(q.Difficulty)}]").FontSize(8.5f).FontColor(Muted);
                                    });
                                    var choices = q.Choices ?? new();
                                    if (q.Type == "mcq" && choices.Count > 0)
                                        for (int i = 0; i < choices.Count; i++)
                                            qc.Item().PaddingLeft(18).Text($"{(char)('A' + i)}. {S(choices[i])}");
                                    else
                                        qc.Item().PaddingLeft(18).Text("Short answer").Italic().FontSize(9).FontColor(Muted);
                                });
                            }
                        }
                    }
                }

                // ----- Answer key (new page, so students can test themselves first) -----
                if (allQuestions.Count > 0)
                {
                    col.Item().PageBreak();
                    col.Item().Text("Answer key").FontSize(18).Bold().FontColor(Accent);
                    for (int i = 0; i < allQuestions.Count; i++)
                    {
                        var q = allQuestions[i];
                        var choices = q.Choices ?? new();
                        var index = choices.FindIndex(c => string.Equals(c?.Trim(), q.Answer?.Trim(), StringComparison.OrdinalIgnoreCase));
                        var answer = index >= 0 ? $"{(char)('A' + index)}. {S(q.Answer)}" : S(q.Answer);
                        var pages = q.SourcePages is { Count: > 0 } ? $"  (p. {string.Join(", ", q.SourcePages)})" : "";

                        col.Item().PaddingTop(6).ShowEntire().Column(ac =>
                        {
                            ac.Item().Text(t =>
                            {
                                t.Span($"Q{i + 1}. ").Bold();
                                t.Span(answer).SemiBold();
                                t.Span(pages).FontSize(8.5f).FontColor(Muted);
                            });
                            if (!string.IsNullOrWhiteSpace(q.Explanation))
                                ac.Item().PaddingLeft(18).Text(q.Explanation).FontSize(9.5f).FontColor(Colors.Grey.Darken2);
                        });
                    }
                }
            });

            page.Footer().AlignCenter().Text(t =>
            {
                t.DefaultTextStyle(s => s.FontSize(8.5f).FontColor(Muted));
                t.Span("Page ");
                t.CurrentPageNumber();
                t.Span(" of ");
                t.TotalPages();
            });
        })).GeneratePdf();
    }

    // The AI can return null in any field: never pass null to QuestPDF
    private static string S(string? value) => value ?? string.Empty;

    private static void SectionTitle(ColumnDescriptor col, string title) =>
        col.Item().PaddingTop(18).PaddingBottom(4).Text(title).FontSize(15).Bold().FontColor(Accent);

    private static void Bullet(ColumnDescriptor col, string text) =>
        col.Item().PaddingLeft(10).Row(r =>
        {
            r.ConstantItem(12).Text("•");
            r.RelativeItem().Text(text);
        });

    private static IContainer HeaderCell(IContainer c) =>
        c.BorderBottom(1).BorderColor(Colors.Grey.Darken1).PaddingVertical(4).DefaultTextStyle(s => s.SemiBold());

    private static IContainer BodyCell(IContainer c) =>
        c.BorderBottom(1).BorderColor(Colors.Grey.Lighten2).PaddingVertical(4);
}
