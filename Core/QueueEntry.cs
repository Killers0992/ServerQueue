using LabApi.Events.Arguments.PlayerEvents;
using Mirror;

namespace ServerQueue.Core;

/// <summary>
/// Stores the state of one client waiting in ServerQueue.
/// </summary>
internal sealed class QueueEntry
{
    public QueueEntry(PlayerAuthenticatingEventArgs arguments)
    {
        Arguments = arguments;
        Connection = arguments.Connection;
        CreatedAt = DateTime.UtcNow;
        LastPosition = -1;
        LastQueueLength = -1;
    }

    public PlayerAuthenticatingEventArgs Arguments { get; }

    public NetworkConnectionToClient Connection { get; }

    public DateTime CreatedAt { get; }

    public TimeSpan TimeInQueue => DateTime.UtcNow - CreatedAt;

    public int LastPosition { get; private set; }

    public int LastQueueLength { get; private set; }

    public TaskCompletionSource<bool> SlotAvailable { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private CancellationTokenRegistration _cancellationRegistration;

    public void RegisterCancellation()
    {
        _cancellationRegistration = Arguments.CancellationToken.Register(static state => ((QueueEntry)state!).SlotAvailable.TrySetCanceled(), this);
    }

    public void Admit()
    {
        _cancellationRegistration.Dispose();
        SlotAvailable.TrySetResult(true);
    }

    public void Cancel(string reason = "Authentication was cancelled.")
    {
        _cancellationRegistration.Dispose();
        Arguments.Reject(reason);
        SlotAvailable.TrySetResult(false);
    }

    public bool UpdateMessageState(int position, int queueLength, bool force)
    {
        bool changed = LastPosition != position || LastQueueLength != queueLength;

        LastPosition = position;
        LastQueueLength = queueLength;

        return force || changed;
    }
}
