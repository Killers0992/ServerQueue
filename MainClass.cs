using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Events.Attributes;
using LabApi.Events.Handlers;
using LabApi.Features.Wrappers;
using LabApi.Loader.Features.Plugins;
using LabApi.Loader.Features.Plugins.Enums;
using Mirror;
using ServerQueue.Core;

namespace ServerQueue;

public sealed class MainClass : Plugin
{
    public static MainClass? Instance { get; private set; }

    private ServerQueueAuthenticator? _queue;

    public override string Name => "ServerQueue";
    public override string Description => "Queues clients while the server is full.";
    public override string Author => "Killers0992";
    public override Version Version => new(1, 0, 0);
    public override Version RequiredApiVersion => new(2, 0, 1);
    public override LoadPriority Priority => LoadPriority.Highest;

    public int QueueLength => _queue?.QueueLength ?? 0;
    public int EffectiveOnlinePlayers => Player.Count;
    public int MaxPlayers => Server.MaxPlayers;

    public override void Enable()
    {
        Instance = this;
        TryInstallQueueStage();

        if (_queue != null)
        {
            PlayerEvents.Authenticating += OnAuthenticating;
        }
    }

    [EventPriority(LoadPriority.Highest)]
    private Task OnAuthenticating(PlayerAuthenticatingEventArgs args)
    {
        return _queue?.WaitForSlotAsync(args) ?? Task.CompletedTask;
    }

    private void TryInstallQueueStage()
    {
        NetworkManager? manager = NetworkManager.singleton;
        if (manager == null)
        {
            return;
        }

        _queue = manager.gameObject.GetComponent<ServerQueueAuthenticator>() ?? manager.gameObject.AddComponent<ServerQueueAuthenticator>();
        _queue.Bind(this);
    }

    public override void Disable()
    {
        if (_queue != null)
        {
            PlayerEvents.Authenticating -= OnAuthenticating;

            _queue.Shutdown();

            UnityEngine.Object.Destroy(_queue);
            _queue = null;
        }

        Instance = null;
    }
}