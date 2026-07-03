using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace GpsTracking.Hubs;

[Authorize]
public class TrackingHub : Hub
{
    private readonly ILogger<TrackingHub> _logger;
    public TrackingHub(ILogger<TrackingHub> logger) => _logger = logger;

    public override async Task OnConnectedAsync()
    {
        _logger.LogInformation("[SignalR] Client connected: {Id}", Context.ConnectionId);
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? ex)
    {
        _logger.LogInformation("[SignalR] Client disconnected: {Id}", Context.ConnectionId);
        await base.OnDisconnectedAsync(ex);
    }

    /// <summary>
    /// Client calls this to subscribe to a specific vehicle group
    /// </summary>
    public async Task SubscribeVehicle(int vehicleId)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, $"vehicle_{vehicleId}");
        _logger.LogInformation("[SignalR] {Id} subscribed to vehicle {VId}",
            Context.ConnectionId, vehicleId);
    }

    public async Task UnsubscribeVehicle(int vehicleId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"vehicle_{vehicleId}");
    }
}
