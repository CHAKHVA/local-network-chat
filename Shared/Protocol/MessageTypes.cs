namespace Shared.Protocol;

public static class MessageTypes
{
    public const string Discover = "DISCOVER";
    public const string Handshake = "HANDSHAKE";
    public const string HandshakeAck = "HANDSHAKE_ACK";
    public const string HandshakeReject = "HANDSHAKE_REJECT";
    public const string Text = "TEXT";
    public const string TextAck = "TEXT_ACK";
    public const string Close = "CLOSE";
    public const string CloseAck = "CLOSE_ACK";
}
