using System.Net;
using System.Net.Sockets;
using Shared.Models;
using Shared.Protocol;

Console.Write("Your nickname: ");
string initiatorNickname = Console.ReadLine()?.Trim() ?? "Initiator";

Console.Write("Recipient nickname: ");
string recipientNickname = Console.ReadLine()?.Trim() ?? string.Empty;

Console.Write($"TCP port [{ProtocolConstants.DefaultTcpPort}]: ");
string portInput = Console.ReadLine()?.Trim() ?? string.Empty;
int tcpPort = int.TryParse(portInput, out int p) ? p : ProtocolConstants.DefaultTcpPort;

Console.Write("Deadline in seconds [60]: ");
string deadlineInput = Console.ReadLine()?.Trim() ?? string.Empty;
int deadlineSeconds = int.TryParse(deadlineInput, out int d) ? d : 60;

DateTime deadline = DateTime.UtcNow.AddSeconds(deadlineSeconds);
string requestId = Guid.NewGuid().ToString("N");

// Start TCP listener before broadcasting to avoid race condition
var listener = new TcpListener(IPAddress.Any, tcpPort);
listener.Start();
Console.WriteLine($"[*] Listening on TCP port {tcpPort}");

// Send UDP broadcast
using (var udpClient = new UdpClient())
{
    udpClient.EnableBroadcast = true;
    var payload = new DiscoverPayload
    {
        Nickname = recipientNickname,
        Deadline = deadline,
        TcpPort = tcpPort,
        RequestId = requestId
    };
    byte[] frame = FrameSerializer.Encode(MessageTypes.Discover, payload);
    var broadcastEp = new IPEndPoint(IPAddress.Broadcast, ProtocolConstants.UdpBroadcastPort);
    udpClient.Send(frame, frame.Length, broadcastEp);
    Console.WriteLine($"[*] Broadcast DISCOVER for '{recipientNickname}' (requestId={requestId}, deadline={deadlineSeconds}s)");
}

// Accept TCP connection within deadline
TcpClient tcpClient;
using (var cts = new CancellationTokenSource(deadline - DateTime.UtcNow))
{
    try
    {
        tcpClient = await listener.AcceptTcpClientAsync(cts.Token);
        Console.WriteLine($"[*] TCP connection from {tcpClient.Client.RemoteEndPoint}");
    }
    catch (OperationCanceledException)
    {
        Console.WriteLine("[!] Deadline expired. No connection received.");
        listener.Stop();
        return;
    }
}

listener.Stop();

using var channel = new FrameChannel(tcpClient);

// Handshake
using (var cts = new CancellationTokenSource(ProtocolConstants.HandshakeTimeoutMs))
{
    string? line;
    try
    {
        line = await channel.ReceiveLineAsync(cts.Token);
    }
    catch (OperationCanceledException)
    {
        Console.WriteLine("[!] Timed out waiting for HANDSHAKE.");
        return;
    }

    if (line is null || !FrameSerializer.TryDecode(line, out var msgType, out var rawJson)
                     || msgType != MessageTypes.Handshake)
    {
        await channel.SendAsync(MessageTypes.HandshakeReject,
            new HandshakeRejectPayload { Reason = "Expected HANDSHAKE" });
        return;
    }

    var hs = FrameSerializer.DeserializePayload<HandshakePayload>(rawJson);

    if (hs is null || hs.RequestId != requestId)
    {
        await channel.SendAsync(MessageTypes.HandshakeReject,
            new HandshakeRejectPayload { Reason = "Invalid requestId" });
        return;
    }

    if (DateTime.UtcNow > deadline)
    {
        await channel.SendAsync(MessageTypes.HandshakeReject,
            new HandshakeRejectPayload { Reason = "Deadline expired" });
        return;
    }

    await channel.SendAsync(MessageTypes.HandshakeAck,
        new HandshakeAckPayload { Message = $"Welcome, {recipientNickname}!" });
    Console.WriteLine("[*] Handshake accepted. You go first.");
}

// Chat loop - Initiator sends first, then waits for reply
while (true)
{
    Console.Write($"{initiatorNickname}> ");
    string? input = Console.ReadLine();

    if (input is null || input.Trim() == "/quit")
    {
        await channel.SendAsync(MessageTypes.Close, new ClosePayload { Reason = "User quit" });
        using var cts = new CancellationTokenSource(ProtocolConstants.AckTimeoutMs);
        try { await channel.ReceiveLineAsync(cts.Token); } catch { /* ignore */ }
        break;
    }

    await channel.SendAsync(MessageTypes.Text, new TextPayload { Content = input });

    // Step 1: wait for TEXT_ACK
    string? ackLine;
    using (var cts = new CancellationTokenSource(ProtocolConstants.AckTimeoutMs))
    {
        try
        {
            ackLine = await channel.ReceiveLineAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("[!] No response received. Connection may be lost.");
            break;
        }
    }

    if (ackLine is null)
    {
        Console.WriteLine("[!] Connection closed by recipient.");
        break;
    }

    if (!FrameSerializer.TryDecode(ackLine, out var ackType, out var ackJson))
    {
        Console.WriteLine("[!] Malformed response. Closing.");
        break;
    }

    if (ackType == MessageTypes.Close)
    {
        var closePayload = FrameSerializer.DeserializePayload<ClosePayload>(ackJson);
        Console.WriteLine($"[*] Recipient closed the connection: {closePayload?.Reason}");
        await channel.SendAsync(MessageTypes.CloseAck, new CloseAckPayload());
        break;
    }

    if (ackType != MessageTypes.TextAck)
    {
        Console.WriteLine($"[!] Unexpected message type: {ackType}. Closing.");
        break;
    }

    // Step 2: wait for Recipient's reply TEXT
    string? replyLine;
    using (var cts = new CancellationTokenSource(ProtocolConstants.AckTimeoutMs))
    {
        try
        {
            replyLine = await channel.ReceiveLineAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("[!] No reply received. Connection may be lost.");
            break;
        }
    }

    if (replyLine is null)
    {
        Console.WriteLine("[!] Connection closed by recipient.");
        break;
    }

    if (!FrameSerializer.TryDecode(replyLine, out var replyType, out var replyJson))
    {
        Console.WriteLine("[!] Malformed reply. Closing.");
        break;
    }

    if (replyType == MessageTypes.Close)
    {
        var closePayload = FrameSerializer.DeserializePayload<ClosePayload>(replyJson);
        Console.WriteLine($"[*] Recipient closed the connection: {closePayload?.Reason}");
        await channel.SendAsync(MessageTypes.CloseAck, new CloseAckPayload());
        break;
    }

    if (replyType != MessageTypes.Text)
    {
        Console.WriteLine($"[!] Unexpected message type: {replyType}. Closing.");
        break;
    }

    var replyPayload = FrameSerializer.DeserializePayload<TextPayload>(replyJson);
    Console.WriteLine($"{recipientNickname}: {replyPayload?.Content}");

    // Step 3: send TEXT_ACK for Recipient's reply
    await channel.SendAsync(MessageTypes.TextAck, new TextAckPayload());
}

Console.WriteLine("[*] Session ended.");
