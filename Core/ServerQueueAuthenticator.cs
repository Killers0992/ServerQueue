using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Features.Wrappers;
using Mirror;
using System.Text;
using UnityEngine;

namespace ServerQueue.Core;

public sealed class ServerQueueAuthenticator : MonoBehaviour
{
    private readonly List<QueueEntry> _queue = new();
    private readonly HashSet<NetworkConnectionToClient> _admittedUntilReady = new();

    private MainClass? _plugin;
    private float _nextQueueRefresh;

    public int QueueLength => _queue.Count;

    public void Bind(MainClass plugin)
    {
        _plugin = plugin;
    }

    public async Task WaitForSlotAsync(PlayerAuthenticatingEventArgs args)
    {
        NetworkConnectionToClient connection = args.Connection;

        if (_plugin == null)
        {
            args.Reject("ServerQueue is not ready.");
            return;
        }

        if (args.CancellationToken.IsCancellationRequested)
        {
            args.Reject("Authentication was cancelled.");
            return;
        }

        if (_admittedUntilReady.Contains(connection))
            return;

        if (_queue.Count > 0 || !HasAvailableSlot())
        {
            QueueEntry entry = new(args);
            _queue.Add(entry);
            entry.RegisterCancellation();

            int position = _queue.Count;
            int queueLength = _queue.Count;
            entry.UpdateMessageState(position, queueLength, force: true);

            await entry.Arguments.ShowMessageAsync(BuildQueueMessage(entry, position, queueLength));
            await entry.SlotAvailable.Task;
            return;
        }

        _admittedUntilReady.Add(connection);
        return;
    }

    public void ProcessQueueNow()
    {
        CleanupConnections();

        while (_queue.Count > 0 && HasAvailableSlot())
        {
            QueueEntry entry = _queue[0];
            _queue.RemoveAt(0);

            if (!IsConnectionAlive(entry.Connection))
            {
                entry.Cancel();
                continue;
            }

            _admittedUntilReady.Add(entry.Connection);
            _ = entry.Arguments.ClearMessageAsync();
            entry.Admit();
        }

        RefreshQueueMessages();
    }

    public void Shutdown()
    {
        foreach (QueueEntry entry in _queue)
        {
            entry.Cancel();

            if (IsConnectionAlive(entry.Connection))
                entry.Connection.Disconnect();
        }

        _queue.Clear();
        _admittedUntilReady.Clear();
        _plugin = null;
    }

    private void Update()
    {
        if (_plugin == null)
            return;

        ProcessQueueNow();

        if (Time.unscaledTime >= _nextQueueRefresh)
        {
            _nextQueueRefresh = Time.unscaledTime + 1f;
            RefreshQueueMessages(force: true);
        }
    }

    private void CleanupConnections()
    {
        for (int index = _queue.Count - 1; index >= 0; index--)
        {
            if (!IsConnectionAlive(_queue[index].Connection))
            {
                _queue[index].Cancel();
                _queue.RemoveAt(index);
            }
        }

        if (_admittedUntilReady.Count == 0)
            return;

        List<NetworkConnectionToClient>? toRemove = null;

        foreach (NetworkConnectionToClient connection in _admittedUntilReady)
        {
            if (!IsConnectionAlive(connection) || connection.isReady)
                (toRemove ??= new List<NetworkConnectionToClient>()).Add(connection);
        }

        if (toRemove == null)
            return;

        foreach (NetworkConnectionToClient connection in toRemove)
            _admittedUntilReady.Remove(connection);
    }

    private bool HasAvailableSlot()
    {
        int maxPlayers = Server.MaxPlayers;

        return maxPlayers > 0 && Player.Count < maxPlayers;
    }

    private bool IsConnectionAlive(NetworkConnectionToClient connection)
    {
        if (connection == null || !NetworkServer.active)
            return false;

        return NetworkServer.connections.TryGetValue(connection.connectionId, out NetworkConnectionToClient? current) && current == connection;
    }

    private void RefreshQueueMessages(bool force = false)
    {
        int queueLength = _queue.Count;

        for (int index = 0; index < _queue.Count; index++)
        {
            QueueEntry entry = _queue[index];
            int position = index + 1;
            bool changed = entry.UpdateMessageState(position, queueLength, force);

            if (changed && IsConnectionAlive(entry.Connection))
                _ = entry.Arguments.ShowMessageAsync(BuildQueueMessage(entry, position, queueLength));
        }
    }

    private string BuildQueueMessage(QueueEntry entry, int position, int queueLength)
    {
        StringBuilder sb = new StringBuilder();

        sb.AppendLine("<align=center>Server is full !");
        sb.AppendLine();
        sb.AppendLine($"Position in queue <color=orange>{position}</color>/<color=orange>{queueLength}</color>");
        sb.AppendLine($"Players on the server <color=green>{Player.Count}</color>/<color=green>{Server.MaxPlayers}</color>");
        sb.AppendLine();
        sb.AppendLine("You will be connected automatically when a slot is available.");
        sb.AppendLine();
        sb.AppendLine($"Time in queue: <color=yellow>" + entry.TimeInQueue.ToString(@"hh\:mm\:ss") + "</color>");

        return sb.ToString();
    }
}
