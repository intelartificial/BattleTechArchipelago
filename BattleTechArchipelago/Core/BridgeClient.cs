using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace BattleTechArchipelago.Core;

public enum BridgeEventType
{
    Connected,
    Message,
    Disconnected,
}

public readonly struct BridgeEvent
{
    public BridgeEvent(BridgeEventType type, string line = null)
    {
        Type = type;
        Line = line;
    }

    public BridgeEventType Type { get; }
    public string Line { get; }
}

/// <summary>
/// Keeps a connection to the client on this computer. All network access happens on background threads, and events are
/// collected with <see cref="TryGetEvent"/> from the main thread.
/// </summary>
public sealed class BridgeClient : IDisposable
{
    private readonly int _port;
    private readonly int _retryMilliseconds;
    private readonly ConcurrentQueue<BridgeEvent> _events = new();
    private readonly ManualResetEvent _stop = new(false);
    private readonly Thread _thread;
    private volatile Connection _connection;

    public BridgeClient(int port, int retryMilliseconds = 2000)
    {
        _port = port;
        _retryMilliseconds = retryMilliseconds;
        _thread = new Thread(Run) { IsBackground = true, Name = "Archipelago client connection" };
    }

    public void Start() => _thread.Start();

    public bool TryGetEvent(out BridgeEvent bridgeEvent) => _events.TryDequeue(out bridgeEvent);

    /// <summary>Never blocks. Without a connection the line is dropped, because everything is sent again on connecting.</summary>
    public void Send(string line) => _connection?.Send(line);

    private void Run()
    {
        while (!_stop.WaitOne(0))
        {
            var connected = false;
            try
            {
                using var tcp = new TcpClient(AddressFamily.InterNetwork) { NoDelay = true };
                tcp.Connect(IPAddress.Loopback, _port);
                using var connection = new Connection(tcp);
                _connection = connection;
                connected = true;
                _events.Enqueue(new BridgeEvent(BridgeEventType.Connected));
                while (connection.Reader.ReadLine() is { } line)
                {
                    _events.Enqueue(new BridgeEvent(BridgeEventType.Message, line));
                }
            }
            catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException
                                          or InvalidOperationException)
            {
                // The client is not running or was closed. Try again below.
            }
            finally
            {
                _connection = null;
            }
            if (connected)
            {
                _events.Enqueue(new BridgeEvent(BridgeEventType.Disconnected));
            }
            _stop.WaitOne(_retryMilliseconds);
        }
    }

    public void Dispose()
    {
        _stop.Set();
        _connection?.Dispose();
    }

    private sealed class Connection : IDisposable
    {
        private static readonly UTF8Encoding Encoding = new(false);
        private readonly TcpClient _tcp;
        private readonly NetworkStream _stream;
        private readonly BlockingCollection<string> _outgoing = new();

        public Connection(TcpClient tcp)
        {
            _tcp = tcp;
            _stream = tcp.GetStream();
            Reader = new StreamReader(_stream, Encoding);
            new Thread(Write) { IsBackground = true, Name = "Archipelago client sender" }.Start();
        }

        public StreamReader Reader { get; }

        public void Send(string line)
        {
            try
            {
                _outgoing.Add(line);
            }
            catch (InvalidOperationException)
            {
                // The connection was closed in the meantime.
            }
        }

        private void Write()
        {
            try
            {
                foreach (var line in _outgoing.GetConsumingEnumerable())
                {
                    var bytes = Encoding.GetBytes(line + "\n");
                    _stream.Write(bytes, 0, bytes.Length);
                }
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException)
            {
                _tcp.Close();
            }
        }

        public void Dispose()
        {
            _outgoing.CompleteAdding();
            _tcp.Close();
        }
    }
}
