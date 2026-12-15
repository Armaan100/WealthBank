using System.Threading.Channels;
using WealthBank.Application.Abstractions;

namespace WealthBank.Infrastructure.Notifications;

/// <summary>
/// A singleton, in-process queue (see IEmailQueue's doc comment for why
/// this is in-memory, not a durable queue). Unbounded: an email send is
/// small and infrequent enough that back-pressure was never a real risk
/// here, unlike e.g. a file upload.
/// </summary>
public sealed class EmailQueue : IEmailQueue
{
    private readonly Channel<QueuedEmail> channel = Channel.CreateUnbounded<QueuedEmail>();

    public ChannelReader<QueuedEmail> Reader => channel.Reader;

    public void Enqueue(QueuedEmail email) => channel.Writer.TryWrite(email);
}
