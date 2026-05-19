using System.Net;
using System.Net.Sockets;
using System.Text;
using Shared.Models;
using Shared.Protocol;

Console.Write("Your nickname: ");
string myNickname = Console.ReadLine()?.Trim() ?? "Recipient";

Console.WriteLine($"[*] Listening for DISCOVER on UDP port {ProtocolConstants.UdpBroadcastPort}...");

using var udp = new UdpClient(ProtocolConstants.UdpBroadcastPort);
udp.EnableBroadcast = true;

while (true)
{
    UdpReceiveResult result = await udp.ReceiveAsync();
    string text = Encoding.UTF8.GetString(result.Buffer).TrimEnd('\n');

    if (!FrameSerializer.TryDecode(text, out var msgType, out var rawJson))
        continue;
    if (msgType != MessageTypes.Discover)
        continue;

    var discover = FrameSerializer.DeserializePayload<DiscoverPayload>(rawJson);
    if (discover is null) continue;

    if (!discover.Nickname.Equals(myNickname, StringComparison.OrdinalIgnoreCase))
        continue;

    if (DateTime.UtcNow > discover.Deadline)
    {
        Console.WriteLine("[!] Received DISCOVER but deadline already passed. Ignoring.");
        continue;
    }

    Console.WriteLine($"[*] DISCOVER from {result.RemoteEndPoint.Address} - connection request for '{myNickname}'");
    Console.Write("Accept connection? [y/n]: ");
    string? answer = Console.ReadLine();
    if (answer?.Trim().ToLower() != "y") continue;

    await ConnectAndChatAsync(result.RemoteEndPoint.Address, discover, myNickname);
    break;
}

static async Task ConnectAndChatAsync(IPAddress initiatorIp, DiscoverPayload discover, string myNickname)
{
    using var tcpClient = new TcpClient();

    try
    {
        await tcpClient.ConnectAsync(initiatorIp, discover.TcpPort);
    }
    catch (SocketException ex)
    {
        Console.WriteLine($"[!] Could not connect to {initiatorIp}:{discover.TcpPort} - {ex.Message}");
        return;
    }

    Console.WriteLine($"[*] Connected to {initiatorIp}:{discover.TcpPort}");

    using var channel = new FrameChannel(tcpClient);

    // Send HANDSHAKE
    await channel.SendAsync(MessageTypes.Handshake, new HandshakePayload { RequestId = discover.RequestId });

    // Wait for HANDSHAKE_ACK or HANDSHAKE_REJECT
    using (var cts = new CancellationTokenSource(ProtocolConstants.HandshakeTimeoutMs))
    {
        string? line;
        try
        {
            line = await channel.ReceiveLineAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("[!] Timed out waiting for handshake response.");
            return;
        }

        if (line is null || !FrameSerializer.TryDecode(line, out var hsType, out var hsJson))
        {
            Console.WriteLine("[!] No response from initiator. Disconnecting.");
            return;
        }

        if (hsType == MessageTypes.HandshakeReject)
        {
            var reject = FrameSerializer.DeserializePayload<HandshakeRejectPayload>(hsJson);
            Console.WriteLine($"[!] Connection rejected: {reject?.Reason}");
            return;
        }

        if (hsType != MessageTypes.HandshakeAck)
        {
            Console.WriteLine($"[!] Unexpected message type: {hsType}. Disconnecting.");
            return;
        }

        var ack = FrameSerializer.DeserializePayload<HandshakeAckPayload>(hsJson);
        Console.WriteLine($"[*] Handshake accepted: {ack?.Message}");
    }

    // Chat loop - Recipient waits for TEXT first
    while (true)
    {
        using var cts = new CancellationTokenSource(ProtocolConstants.AckTimeoutMs);
        string? line;
        try
        {
            line = await channel.ReceiveLineAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("[!] No message received. Connection may be lost.");
            break;
        }

        if (line is null)
        {
            Console.WriteLine("[!] Connection closed by initiator.");
            break;
        }

        if (!FrameSerializer.TryDecode(line, out var type, out var json))
        {
            Console.WriteLine("[!] Malformed message. Closing.");
            break;
        }

        if (type == MessageTypes.Close)
        {
            var closePayload = FrameSerializer.DeserializePayload<ClosePayload>(json);
            Console.WriteLine($"[*] Initiator closed the connection: {closePayload?.Reason}");
            await channel.SendAsync(MessageTypes.CloseAck, new CloseAckPayload());
            break;
        }

        if (type != MessageTypes.Text)
        {
            Console.WriteLine($"[!] Unexpected message type: {type}. Closing.");
            break;
        }

        var textPayload = FrameSerializer.DeserializePayload<TextPayload>(json);
        Console.WriteLine($"Initiator: {textPayload?.Content}");

        // Send TEXT_ACK
        await channel.SendAsync(MessageTypes.TextAck, new TextAckPayload());

        // Read and send reply
        Console.Write($"{myNickname}> ");
        string? reply = Console.ReadLine();

        if (reply is null || reply.Trim() == "/quit")
        {
            await channel.SendAsync(MessageTypes.Close, new ClosePayload { Reason = "User quit" });
            using var closeCts = new CancellationTokenSource(ProtocolConstants.AckTimeoutMs);
            try { await channel.ReceiveLineAsync(closeCts.Token); } catch { /* ignore */ }
            break;
        }

        await channel.SendAsync(MessageTypes.Text, new TextPayload { Content = reply });

        // Wait for TEXT_ACK from initiator
        using (var ackCts = new CancellationTokenSource(ProtocolConstants.AckTimeoutMs))
        {
            string? ackLine;
            try
            {
                ackLine = await channel.ReceiveLineAsync(ackCts.Token);
            }
            catch (OperationCanceledException)
            {
                Console.WriteLine("[!] No ACK received. Connection may be lost.");
                break;
            }

            if (ackLine is null || !FrameSerializer.TryDecode(ackLine, out var ackType, out _)
                                || ackType != MessageTypes.TextAck)
            {
                Console.WriteLine("[!] Expected TEXT_ACK. Closing.");
                break;
            }
        }
    }

    Console.WriteLine("[*] Session ended.");
}
