using System;
using SmartCertify.Application.Interfaces;
using System.Threading.Channels;


namespace SmartCertify.Infrastructure;

public class StudyProcessingQueue : IStudyProcessingQueue
{  
    // It means your queue will store integer values.
    //  .CreateUnbounded<int>() creates a channel that can hold an unlimited number of integer values.
    private readonly Channel<int> channel = Channel.CreateUnbounded<int>();
    public ValueTask EnqueueAsync(int documentId, CancellationToken ct = default)
    {
      
     return channel.Writer.WriteAsync(documentId,ct);

    }

    public IAsyncEnumerable<int> ReadAllAsync(CancellationToken ct = default)
    {
        return channel.Reader.ReadAllAsync(ct);
    }
}
