using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ControllerWindows.Networking
{
    public class TcpControllerServer : IDisposable
    {
        private readonly int _port = 9999;
        private readonly TcpListener _listener;
        private CancellationTokenSource _cts;

        // Track connected phone nodes
        private readonly ConcurrentDictionary<string, TcpClient> _clients;

        // Custom event for tapping events
        public event EventHandler<TapEventArgs> TapReceived;

        public TcpControllerServer()
        {
            _clients = new ConcurrentDictionary<string, TcpClient>();
            _cts = new CancellationTokenSource();
            _listener = new TcpListener(IPAddress.Any, _port);
        }

        public int Port => _port;

        public void BroadcastMessage(string jsonStr)
        {
            foreach (var kvp in _clients)
            {
                if (kvp.Value.Connected)
                {
                    try
                    {
                        var writer = new StreamWriter(kvp.Value.GetStream()) { AutoFlush = true };
                        writer.WriteLine(jsonStr);
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[TCP Server] Failed broadcast to {kvp.Key}: {ex.Message}");
                    }
                }
            }
        }

        public void Start()
        {
            _listener.Start();
            Debug.WriteLine($"[TCP Server] Listening on port {_port}");
            Task.Run(AcceptClientsAsync);
        }

        private async Task AcceptClientsAsync()
        {
            while (!_cts.Token.IsCancellationRequested)
            {
                try
                {
                    TcpClient client = await _listener.AcceptTcpClientAsync(_cts.Token);
                    Debug.WriteLine($"[TCP Server] Connected client {client.Client.RemoteEndPoint}");
                    _ = HandleClientAsync(client); // fire and forget
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[TCP Server] Accept error: {ex.Message}");
                }
            }
        }

        private async Task HandleClientAsync(TcpClient client)
        {
            using var networkStream = client.GetStream();
            using var reader = new StreamReader(networkStream);
            using var writer = new StreamWriter(networkStream) { AutoFlush = true };

            try
            {
                while (!_cts.Token.IsCancellationRequested && client.Connected)
                {
                    var line = await reader.ReadLineAsync(_cts.Token);
                    if (string.IsNullOrEmpty(line))
                    {
                        break; // Connection closed
                    }

                    ProcessMessage(line, client, writer);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[TCP Server] Client task error: {ex.Message}");
            }
            finally
            {
                // Disconnect processing
                client.Close();
            }
        }

        private void ProcessMessage(string jsonStr, TcpClient client, StreamWriter writer)
        {
            try
            {
                var doc = JsonDocument.Parse(jsonStr);
                string type = doc.RootElement.GetProperty("type").GetString();
                JsonElement payload = doc.RootElement.GetProperty("payload");

                switch (type)
                {
                    case "SYNC_REQ":
                        long t0 = payload.GetProperty("t0").GetInt64();
                        long t1 = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                        long t2 = t1 + 1; // Simulated small processing delay

                        var syncResponse = new
                        {
                            type = "SYNC_ACK",
                            payload = new
                            {
                                t0 = t0,
                                t1 = t1,
                                t2 = t2
                            }
                        };
                        string respJson = JsonSerializer.Serialize(syncResponse);
                        writer.WriteLine(respJson);
                        break;

                    case "IDENTIFY":
                        string nodeId = payload.GetProperty("nodeId").GetString();
                        _clients[nodeId] = client;
                        Debug.WriteLine($"[TCP Server] Registered client {nodeId}");
                        break;

                    case "TAP":
                        string tapNodeId = payload.GetProperty("nodeId").GetString();
                        long timestamp = payload.GetProperty("timestamp").GetInt64();
                        
                        TapReceived?.Invoke(this, new TapEventArgs
                        {
                            NodeId = tapNodeId,
                            Timestamp = timestamp
                        });
                        break;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[TCP Server] Failed to parse msg: {jsonStr}, Err: {ex.Message}");
            }
        }

        public void Stop()
        {
            _cts.Cancel();
            _listener.Stop();
        }

        public void Dispose()
        {
            Stop();
        }
    }

    public class TapEventArgs : EventArgs
    {
        public string NodeId { get; set; }
        public long Timestamp { get; set; }
    }
}