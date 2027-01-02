using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using EvoV.Diagnostics;

namespace EvoV.Overlay
{
    /// <summary>
    /// Lightweight local-only (127.0.0.1) RFC 6455 WebSocket server embedded inside EvoV.dll.
    /// Pushes live HUD state JSON from OnTick to the Ultralight + React overlay and queues any
    /// future UI->Game JSON commands in a thread-safe ConcurrentQueue to be drained on OnTick.
    /// </summary>
    public sealed class OverlayBridgeServer : IDisposable
    {
        private const string ComponentName = "OverlayBridge";
        public const int DefaultPort = 7780;
        private const int MaxPortFallback = 7785;
        private const int MaxIncomingPayloadBytes = 64 * 1024;
        private const int MaxConnectedClients = 4;
        private const int MaxIncomingCommands = 256;
        private const int ClientWriteTimeoutMs = 50;

        private readonly EvoVLogger _logger;
        private readonly object _clientsLock = new object();
        private readonly List<ClientConnection> _clients = new List<ClientConnection>();
        private readonly ConcurrentQueue<string> _incomingCommands = new ConcurrentQueue<string>();

        private TcpListener _listener;
        private Thread _acceptThread;
        private volatile bool _running;
        private volatile bool _disposed;
        private volatile string _lastBroadcastJson;

        public OverlayBridgeServer(EvoVLogger logger = null)
        {
            _logger = logger;
        }

        public int BoundPort { get; private set; }

        public bool IsRunning => _running && !_disposed;

        public int ClientCount
        {
            get
            {
                lock (_clientsLock)
                {
                    return _clients.Count;
                }
            }
        }

        public bool HasConnectedClients => ClientCount > 0;

        public bool Start(int preferredPort = DefaultPort)
        {
            if (_disposed || _running)
            {
                return _running;
            }

            int startPort = preferredPort > 0 ? preferredPort : DefaultPort;
            int endPort = Math.Max(startPort, MaxPortFallback);

            for (int port = startPort; port <= endPort; port++)
            {
                TcpListener candidate = null;
                try
                {
                    candidate = new TcpListener(IPAddress.Loopback, port);
                    candidate.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                    candidate.Start();
                    _listener = candidate;
                    BoundPort = port;
                    _running = true;

                    _acceptThread = new Thread(AcceptLoop)
                    {
                        IsBackground = true,
                        Name = "EvoV-OverlayBridge-Accept"
                    };
                    _acceptThread.Start();

                    _logger?.Info(ComponentName, $"Local WebSocket overlay bridge listening on ws://127.0.0.1:{BoundPort}.");
                    return true;
                }
                catch (SocketException)
                {
                    try { candidate?.Stop(); } catch { }
                }
                catch (Exception ex)
                {
                    try { candidate?.Stop(); } catch { }
                    _logger?.Error(ComponentName, $"Failed to start overlay bridge on port {port}.", ex);
                    return false;
                }
            }

            _logger?.Warn(ComponentName, $"Could not bind overlay bridge on ports {startPort}..{endPort}. Falling back to SHVDN HUD.");
            return false;
        }

        public void BroadcastJson(string json)
        {
            if (_disposed || string.IsNullOrEmpty(json))
            {
                return;
            }

            _lastBroadcastJson = json;

            ClientConnection[] snapshot;
            lock (_clientsLock)
            {
                if (_clients.Count == 0)
                {
                    return;
                }

                snapshot = _clients.ToArray();
            }

            byte[] frame = WebSocketProtocol.EncodeTextFrame(json);
            List<ClientConnection> dead = null;

            for (int i = 0; i < snapshot.Length; i++)
            {
                if (!snapshot[i].TrySendRaw(frame))
                {
                    if (dead == null)
                    {
                        dead = new List<ClientConnection>();
                    }
                    dead.Add(snapshot[i]);
                }
            }

            if (dead != null)
            {
                for (int i = 0; i < dead.Count; i++)
                {
                    RemoveClient(dead[i]);
                }
            }
        }

        public bool TryDequeueCommand(out string commandJson)
        {
            return _incomingCommands.TryDequeue(out commandJson);
        }

        private void AcceptLoop()
        {
            while (_running && !_disposed)
            {
                try
                {
                    TcpClient tcp = _listener.AcceptTcpClient();
                    if (ClientCount >= MaxConnectedClients)
                    {
                        try { tcp.Close(); } catch { }
                        continue;
                    }

                    tcp.NoDelay = true;

                    var clientThread = new Thread(() => HandleClient(tcp))
                    {
                        IsBackground = true,
                        Name = "EvoV-OverlayBridge-Client"
                    };
                    clientThread.Start();
                }
                catch (SocketException)
                {
                    if (!_running || _disposed)
                    {
                        break;
                    }
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    if (_running && !_disposed)
                    {
                        _logger?.Warn(ComponentName, $"Overlay bridge accept error: {ex.Message}");
                    }
                }
            }
        }

        private void HandleClient(TcpClient tcp)
        {
            ClientConnection conn = null;
            try
            {
                NetworkStream stream = tcp.GetStream();
                stream.ReadTimeout = 5000;

                string request = ReadHttpHeaders(stream);
                if (string.IsNullOrEmpty(request))
                {
                    return;
                }

                string wsKey = WebSocketProtocol.ExtractHeaderValue(request, "Sec-WebSocket-Key");
                if (string.IsNullOrWhiteSpace(wsKey))
                {
                    byte[] badReq = Encoding.ASCII.GetBytes("HTTP/1.1 400 Bad Request\r\nConnection: close\r\n\r\n");
                    stream.Write(badReq, 0, badReq.Length);
                    return;
                }

                string acceptKey = WebSocketProtocol.ComputeAcceptKey(wsKey);
                string response =
                    "HTTP/1.1 101 Switching Protocols\r\n" +
                    "Upgrade: websocket\r\n" +
                    "Connection: Upgrade\r\n" +
                    "Sec-WebSocket-Accept: " + acceptKey + "\r\n\r\n";

                byte[] responseBytes = Encoding.ASCII.GetBytes(response);
                stream.Write(responseBytes, 0, responseBytes.Length);
                stream.Flush();

                stream.ReadTimeout = Timeout.Infinite;
                stream.WriteTimeout = ClientWriteTimeoutMs;
                conn = new ClientConnection(tcp, stream);

                lock (_clientsLock)
                {
                    if (_disposed)
                    {
                        return;
                    }
                    _clients.Add(conn);
                }

                _logger?.Info(ComponentName, $"Overlay client connected (active={ClientCount}).");

                // Immediately push latest HUD snapshot so the overlay renders without waiting for next change.
                string initialJson = _lastBroadcastJson;
                if (!string.IsNullOrEmpty(initialJson))
                {
                    conn.TrySendRaw(WebSocketProtocol.EncodeTextFrame(initialJson));
                }

                ReadClientFrames(conn);
            }
            catch (IOException)
            {
                // Normal disconnect
            }
            catch (ObjectDisposedException)
            {
                // Server shutting down
            }
            catch (Exception ex)
            {
                if (!_disposed)
                {
                    _logger?.Warn(ComponentName, $"Overlay client error: {ex.Message}");
                }
            }
            finally
            {
                if (conn != null)
                {
                    RemoveClient(conn);
                }
                else
                {
                    try { tcp.Close(); } catch { }
                }
            }
        }

        private void ReadClientFrames(ClientConnection conn)
        {
            NetworkStream stream = conn.Stream;
            byte[] header = new byte[2];
            byte[] maskKey = new byte[4];

            while (_running && !_disposed && !conn.IsClosed)
            {
                if (!ReadExact(stream, header, 0, 2))
                {
                    break;
                }

                byte opcode = (byte)(header[0] & 0x0F);
                bool masked = (header[1] & 0x80) != 0;
                long payloadLen = header[1] & 0x7F;

                if (payloadLen == 126)
                {
                    byte[] ext = new byte[2];
                    if (!ReadExact(stream, ext, 0, 2)) break;
                    payloadLen = (ext[0] << 8) | ext[1];
                }
                else if (payloadLen == 127)
                {
                    byte[] ext = new byte[8];
                    if (!ReadExact(stream, ext, 0, 8)) break;
                    payloadLen = 0;
                    for (int i = 0; i < 8; i++)
                    {
                        payloadLen = (payloadLen << 8) | ext[i];
                    }
                }

                if (payloadLen < 0 || payloadLen > MaxIncomingPayloadBytes)
                {
                    break;
                }

                if (masked && !ReadExact(stream, maskKey, 0, 4))
                {
                    break;
                }

                byte[] payload = payloadLen > 0 ? new byte[payloadLen] : Array.Empty<byte>();
                if (payloadLen > 0 && !ReadExact(stream, payload, 0, (int)payloadLen))
                {
                    break;
                }

                if (masked && payloadLen > 0)
                {
                    WebSocketProtocol.UnmaskInPlace(payload, 0, (int)payloadLen, maskKey);
                }

                if (opcode == 0x08) // Close
                {
                    conn.TrySendRaw(WebSocketProtocol.EncodeFrame(0x08, Array.Empty<byte>()));
                    break;
                }

                if (opcode == 0x09) // Ping -> Pong
                {
                    conn.TrySendRaw(WebSocketProtocol.EncodeFrame(0x0A, payload));
                    continue;
                }

                if (opcode == 0x01 && payload.Length > 0) // Text frame
                {
                    string message = Encoding.UTF8.GetString(payload);
                    if (!string.IsNullOrWhiteSpace(message) && _incomingCommands.Count < MaxIncomingCommands)
                    {
                        _incomingCommands.Enqueue(message);
                    }
                }
            }
        }

        private static string ReadHttpHeaders(NetworkStream stream)
        {
            byte[] buffer = new byte[4096];
            int total = 0;
            while (total < buffer.Length)
            {
                int read = stream.Read(buffer, total, buffer.Length - total);
                if (read <= 0)
                {
                    return null;
                }

                total += read;
                string text = Encoding.ASCII.GetString(buffer, 0, total);
                if (text.IndexOf("\r\n\r\n", StringComparison.Ordinal) >= 0)
                {
                    return text;
                }
            }

            return null;
        }

        private static bool ReadExact(Stream stream, byte[] buffer, int offset, int count)
        {
            int remaining = count;
            int pos = offset;
            while (remaining > 0)
            {
                int read = stream.Read(buffer, pos, remaining);
                if (read <= 0)
                {
                    return false;
                }
                pos += read;
                remaining -= read;
            }
            return true;
        }

        private void RemoveClient(ClientConnection conn)
        {
            bool removed;
            lock (_clientsLock)
            {
                removed = _clients.Remove(conn);
            }

            conn.Close();
            if (removed && !_disposed)
            {
                _logger?.Info(ComponentName, $"Overlay client disconnected (active={ClientCount}).");
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _running = false;

            try { _listener?.Stop(); } catch { }

            ClientConnection[] snapshot;
            lock (_clientsLock)
            {
                snapshot = _clients.ToArray();
                _clients.Clear();
            }

            for (int i = 0; i < snapshot.Length; i++)
            {
                snapshot[i].Close();
            }
        }

        private sealed class ClientConnection
        {
            private readonly TcpClient _tcp;
            private readonly object _sendLock = new object();
            private volatile bool _closed;

            public ClientConnection(TcpClient tcp, NetworkStream stream)
            {
                _tcp = tcp;
                Stream = stream;
            }

            public NetworkStream Stream { get; }
            public bool IsClosed => _closed;

            public bool TrySendRaw(byte[] bytes)
            {
                if (_closed || bytes == null || bytes.Length == 0)
                {
                    return false;
                }

                lock (_sendLock)
                {
                    if (_closed)
                    {
                        return false;
                    }

                    try
                    {
                        Stream.Write(bytes, 0, bytes.Length);
                        return true;
                    }
                    catch
                    {
                        _closed = true;
                        return false;
                    }
                }
            }

            public void Close()
            {
                if (_closed)
                {
                    return;
                }

                _closed = true;
                try { Stream?.Close(); } catch { }
                try { _tcp?.Close(); } catch { }
            }
        }
    }
}
