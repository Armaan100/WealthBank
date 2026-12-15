namespace WealthBank.Application.Abstractions;

/// <summary>
/// NOTIF-04: "sent asynchronously, so a failed email does not fail the
/// business action. Failed sends are retried." Enqueue returns immediately -
/// the actual SMTP call happens later, off the request thread, in
/// EmailDispatcherBackgroundService. In-memory only (lost on a restart,
/// same "local/dev-appropriate, cloud-native swap later" boundary as
/// NoOpMalwareScanner) - in AWS this becomes an SQS queue consumed by a
/// worker, same interface.
/// </summary>
public interface IEmailQueue
{
    void Enqueue(QueuedEmail email);
}

public sealed record QueuedEmail(string ToEmail, string Subject, string HtmlBody);
