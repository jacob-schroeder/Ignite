using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace Ignite.ModelHosting.Harnesses;

public static class HarnessEndpoint
{
    public const string Alias = "ignite-active";
    public static int Port { get; } = ReadPort();
    public const string Host = "127.0.0.1";
    public static string BaseUrl => $"http://{Host}:{Port}/v1";

    private static int ReadPort()
    {
        var configured = Environment.GetEnvironmentVariable("IGNITE_HARNESS_PORT");
        if (string.IsNullOrEmpty(configured)) return 8100;
        if (int.TryParse(configured, NumberStyles.None, CultureInfo.InvariantCulture, out var port) && port is > 0 and <= 65535)
            return port;
        throw new ArgumentException("IGNITE_HARNESS_PORT must be a port number from 1 to 65535.");
    }

    public static void EnsurePortAvailable()
    {
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            socket.Bind(new IPEndPoint(IPAddress.Loopback, Port));
            socket.Listen(1);
        }
        catch (SocketException e) when (e.SocketErrorCode == SocketError.AddressAlreadyInUse)
        {
            throw new InvalidOperationException($"Port {Port} is in use. Stop the process using that port, then try again.", e);
        }
    }
}
