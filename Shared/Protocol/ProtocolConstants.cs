namespace Shared.Protocol;

public static class ProtocolConstants
{
    public const int UdpBroadcastPort = 45678;
    public const int DefaultTcpPort = 5001;
    public const int HandshakeTimeoutMs = 30_000;
    public const int AckTimeoutMs = 15_000;
}
