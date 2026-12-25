using SmartCertify.Application.Interfaces;

namespace SmartCertify.API.BackgroundServices;

/// Runs for the app's whole lifetime and processes one document at a time
/// (a local LLM can't usefully run several jobs in parallel).
public class StudyProcessingWorker(
    IStudyProcessingQueue queue,
    IServiceScopeFactory scopeFactory,
    ILogger<StudyProcessingWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();   // don't block app startup
        await RequeueUnfinishedAsync(stoppingToken);

        await foreach (var documentId in queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                // A BackgroundService is a singleton, but DbContext is scoped → create a scope per job
                using var scope = scopeFactory.CreateScope();
                var generator = scope.ServiceProvider.GetRequiredService<IStudyRoadmapGenerator>();
                await generator.ProcessAsync(documentId, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unexpected error while processing study document {DocumentId}", documentId);
            }
        }
    }

    private async Task RequeueUnfinishedAsync(CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var repository = scope.ServiceProvider.GetRequiredService<IStudyDocumentRepository>();
            foreach (var id in await repository.GetUnfinishedIdsAsync(ct))
                await queue.EnqueueAsync(id, ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not re-queue unfinished study documents at startup");
        }
    }
}