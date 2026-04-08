using System;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ControllerWindows.Networking
{
    public class UdpDiscoveryServer : IDisposable
    {
        private const int DiscoveryPort = 8888;
        private readonly UdpClient _udpClient;
        private CancellationTokenSource _cts;

        public UdpDiscoveryServer()
        {
            _udpClient = new UdpClient();
            _udpClient.EnableBroadcast = true;
            _cts = new CancellationTokenSource();
        }

        public void StartBroadcasting(int tcpPort)
        {
            Task.Run(async () =>
            {
                var payload = new
                {
                    type = "DISCOVER",
                    payload = new
                    {
                        serverName = "LaptopController",
                        tcpPort = tcpPort
                    }
                };
                var json = JsonSerializer.Serialize(payload) + "\n";
                var bytes = Encoding.UTF8.GetBytes(json);
                var endpoint = new IPEndPoint(IPAddress.Broadcast, DiscoveryPort);

                while (!_cts.Token.IsCancellationRequested)
                {
                    try
                    {
                        await _udpClient.SendAsync(bytes, bytes.Length, endpoint);
                        Debug.WriteLine($"[UDP] Broadcast sent to {DiscoveryPort}");
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[UDP] Broadcast error: {ex.Message}");
                    }

                    // Broadcast every 2 seconds
                    await Task.Delay(2000, _cts.Token);
                }
            }, _cts.Token);
        }

        public void StopBroadcasting()
        {
            _cts.Cancel();
        }

        public void Dispose()
        {
            StopBroadcasting();
            _udpClient.Dispose();
        }
    }
}
