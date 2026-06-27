using System.Net;
using System.Net.Sockets;
using GpsTracking.Services;

namespace GpsTracking.TCP;

public class TcpDeviceServer : BackgroundService
{
    private readonly IConfiguration _config;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<TcpDeviceServer> _logger;
    private readonly Dictionary<string, TcpClient> _connected = new();

    public TcpDeviceServer(IConfiguration config,
        IServiceScopeFactory scopeFactory,
        ILogger<TcpDeviceServer> logger)
    {
        _config = config;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        int port = _config.GetValue<int>("Tcp:Port", 5027);
        var listener = new TcpListener(IPAddress.Any, port);
        listener.Start();
        _logger.LogInformation("[TCP] Listening on port {Port}", port);

        while (!ct.IsCancellationRequested)
        {
            try
            {
                var client = await listener.AcceptTcpClientAsync(ct);
                _ = HandleClientAsync(client, ct);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[TCP] Accept error");
            }
        }
        listener.Stop();
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken ct)
    {
        string? imei = null;
        int timeoutMs = _config.GetValue<int>("Tcp:DeviceTimeoutMs", 120000);
        client.ReceiveTimeout = timeoutMs;
        client.SendTimeout    = 5000;

        using var stream = client.GetStream();
        var buffer = new List<byte>();
        var readBuf = new byte[4096];

        try
        {
            bool imeiReceived = false;

            while (!ct.IsCancellationRequested && client.Connected)
            {
                int n = await stream.ReadAsync(readBuf, 0, readBuf.Length, ct);
                if (n == 0) break;

                buffer.AddRange(readBuf[..n]);
                var data = buffer.ToArray();

                // Step 1 — IMEI handshake
                if (!imeiReceived)
                {
                    imei = Codec8Parser.ParseImei(data);
                    if (imei == null) continue;

                    imeiReceived = true;
                    buffer.Clear();

                    using var scope = _scopeFactory.CreateScope();
                    var locationSvc = scope.ServiceProvider.GetRequiredService<LocationService>();
                    var vehicle = await locationSvc.GetVehicleByImeiAsync(imei);

                    if (vehicle == null)
                    {
                        _logger.LogWarning("[TCP] Unknown IMEI {Imei} — rejected", imei);
                        await stream.WriteAsync(new byte[] { 0x00 }, ct);
                        return;
                    }

                    lock (_connected) { _connected[imei] = client; }
                    await stream.WriteAsync(new byte[] { 0x01 }, ct); // Accept
                    _logger.LogInformation("[TCP] Accepted IMEI {Imei} ({VehicleNo})",
                        imei, vehicle.VehicleNo);
                    continue;
                }

                // Step 2 — Codec 8 data
                if (data.Length < 8) continue;
                uint dataLen = (uint)((data[4] << 24) | (data[5] << 16) | (data[6] << 8) | data[7]);
                int expected = 8 + (int)dataLen + 4;
                if (data.Length < expected) continue;

                var packet  = data[..expected];
                buffer.RemoveRange(0, expected);

                var records = Codec8Parser.ParsePacket(packet);
                if (records == null || records.Count == 0)
                {
                    await stream.WriteAsync(new byte[] { 0, 0, 0, 0 }, ct);
                    continue;
                }

                // ACK record count
                var ack = BitConverter.GetBytes(records.Count);
                if (BitConverter.IsLittleEndian) Array.Reverse(ack);
                await stream.WriteAsync(ack, ct);

                // Process records
                using var scope2 = _scopeFactory.CreateScope();
                var svc = scope2.ServiceProvider.GetRequiredService<LocationService>();
                foreach (var rec in records)
                    await svc.HandleUpdateAsync(imei!, rec);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning("[TCP] Device {Imei} error: {Msg}", imei ?? "?", ex.Message);
        }
        finally
        {
            if (imei != null)
            {
                lock (_connected) { _connected.Remove(imei); }
                _logger.LogInformation("[TCP] Disconnected: {Imei}", imei);
            }
            client.Dispose();
        }
    }

    public IReadOnlyList<string> GetConnectedImeis()
    {
        lock (_connected) { return _connected.Keys.ToList(); }
    }
}
