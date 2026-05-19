using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace Shared.Protocol;

public sealed class FrameChannel : IDisposable
{
    private readonly NetworkStream _stream;
    private readonly StreamReader _reader;
    private readonly StreamWriter _writer;
    private bool _disposed;

    public FrameChannel(TcpClient client)
    {
        _stream = client.GetStream();
        _reader = new StreamReader(_stream, Encoding.UTF8, leaveOpen: true);
        _writer = new StreamWriter(_stream, Encoding.UTF8, leaveOpen: true)
        {
            AutoFlush = true,
            NewLine = "\n"
        };
    }

    public async Task SendAsync<T>(string messageType, T payload, CancellationToken ct = default)
    {
        string json = JsonSerializer.Serialize(payload);
        string frame = $"{messageType} {json}";
        await _writer.WriteLineAsync(frame.AsMemory(), ct);
    }

    public async Task<string?> ReceiveLineAsync(CancellationToken ct = default)
        => await _reader.ReadLineAsync(ct);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _writer.Dispose();
        _reader.Dispose();
        _stream.Dispose();
    }
}
