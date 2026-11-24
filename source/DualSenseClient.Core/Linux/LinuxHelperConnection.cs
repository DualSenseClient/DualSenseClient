using System.Net.Sockets;
using System.Text;

namespace DualSenseClient.Core.Linux;

/// <summary>
/// Unix-socket transport for the privileged Linux helper.
/// </summary>
public sealed class LinuxHelperConnection : ILinuxHelperConnection
{
    /// <summary>
    /// Handshake timeout in milliseconds.
    /// </summary>
    private const int HandshakeTimeoutMs = 3000;

    /// <summary>
    /// Attach timeout in milliseconds; one attach shares a single helper deadline.
    /// </summary>
    private const int AttachTimeoutMs = 30000;

    /// <summary>
    /// Detach timeout in milliseconds; detach shares the same helper deadline budget.
    /// </summary>
    private const int DetachTimeoutMs = 30000;

    /// <summary>
    /// Path of the helper socket.
    /// </summary>
    private readonly string _socketPath;

    /// <summary>
    /// Guards the connection state.
    /// </summary>
    private readonly Lock _sync = new Lock();

    /// <summary>
    /// Connected socket, or <c>null</c> while disconnected.
    /// </summary>
    private Socket? _socket;

    /// <summary>
    /// Network stream over <see cref="_socket"/>.
    /// </summary>
    private NetworkStream? _stream;

    /// <summary>
    /// Line reader over <see cref="_stream"/>.
    /// </summary>
    private StreamReader? _reader;

    /// <summary>
    /// Line writer over <see cref="_stream"/>.
    /// </summary>
    private StreamWriter? _writer;

    /// <summary>
    /// Whether the connected helper advertised USB/IP support.
    /// </summary>
    private bool _supportsUsbIp;

    /// <summary>
    /// Whether the connection has been disposed.
    /// </summary>
    private bool _disposed;

    /// <summary>
    /// Creates a client for the given helper socket.
    /// </summary>
    /// <param name="socketPath">Unix socket path.</param>
    public LinuxHelperConnection(string socketPath)
    {
        _socketPath = socketPath;
    }

    /// <inheritdoc/>
    public bool SupportsUsbIp
    {
        get
        {
            lock (_sync)
            {
                return _supportsUsbIp;
            }
        }
    }

    /// <inheritdoc/>
    public bool TryConnect(out string error)
    {
        lock (_sync)
        {
            if (_disposed)
            {
                error = "client disposed";
                return false;
            }

            if (_socket is not null)
            {
                error = string.Empty;
                return true;
            }

            return ConnectLocked(out error);
        }
    }

    /// <inheritdoc/>
    public bool TryUsbIpAttach(string host, int port, string busId, out int? vhciPort, out string? error, out bool rejected)
    {
        vhciPort = null;
        rejected = false;
        lock (_sync)
        {
            if (!EnsureConnectedLocked(out error))
            {
                return false;
            }

            if (!_supportsUsbIp)
            {
                error = LinuxHelperProtocol.UsbIpUnsupportedDetail;
                return false;
            }

            string request = LinuxHelperProtocol.UsbIpAttachRequest(host, port, busId);
            if (!TryExchangeLocked(request, AttachTimeoutMs, out string response, out error))
            {
                // No usable response was received: the request may still have reached the
                // helper and attached the kernel-side device before the response was lost.
                return false;
            }

            if (!LinuxHelperProtocol.TryParseUsbIpAttachResponse(response, out vhciPort, out string commandError))
            {
                // The helper received the request and explicitly rejected it: nothing was
                // attached, so the caller must not send a cleanup detach.
                rejected = true;
                error = commandError;
                return false;
            }

            return true;
        }
    }

    /// <inheritdoc/>
    public bool TryUsbIpDetach(string host, int port, string busId, out string? error)
    {
        lock (_sync)
        {
            if (!EnsureConnectedLocked(out error))
            {
                return false;
            }

            if (!_supportsUsbIp)
            {
                error = LinuxHelperProtocol.UsbIpUnsupportedDetail;
                return false;
            }

            string request = LinuxHelperProtocol.UsbIpDetachRequest(host, port, busId);
            if (!TryExchangeLocked(request, DetachTimeoutMs, out string response, out error))
            {
                return false;
            }

            if (!LinuxHelperProtocol.TryParseCommandResponse(response, out string commandError))
            {
                error = commandError;
                return false;
            }

            return true;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            CloseLocked();
        }
    }

    /// <summary>
    /// Connects and performs the handshake while the caller holds <see cref="_sync"/>.
    /// </summary>
    /// <param name="error">Error text when the connection fails.</param>
    /// <returns><c>true</c> when connected and the protocol matches.</returns>
    private bool ConnectLocked(out string error)
    {
        error = string.Empty;
        try
        {
            Socket socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified)
            {
                SendTimeout = HandshakeTimeoutMs,
                ReceiveTimeout = HandshakeTimeoutMs
            };
            _socket = socket;
            socket.Connect(new UnixDomainSocketEndPoint(_socketPath));

            NetworkStream stream = new NetworkStream(socket, true);
            StreamReader reader = new StreamReader(stream, Encoding.UTF8);
            StreamWriter writer = new StreamWriter(stream, new UTF8Encoding(false))
            {
                AutoFlush = true,
                NewLine = "\n"
            };

            _stream = stream;
            _reader = reader;
            _writer = writer;

            writer.WriteLine(LinuxHelperProtocol.HelloRequest());
            string? line = reader.ReadLine();
            if (line is null)
            {
                error = "helper closed the connection during handshake";
                CloseLocked();
                return false;
            }

            if (!LinuxHelperProtocol.TryParseHelloResponse(line, out int protocol, out _, out bool supportsUsbIp))
            {
                error = $"unexpected handshake response: {line}";
                CloseLocked();
                return false;
            }

            if (protocol != LinuxHelperProtocol.Version)
            {
                error = $"unsupported helper protocol {protocol}";
                CloseLocked();
                return false;
            }

            _supportsUsbIp = supportsUsbIp;
            return true;
        }
        catch (Exception ex) when (ex is SocketException or IOException or ObjectDisposedException)
        {
            error = ex.Message;
            CloseLocked();
            return false;
        }
    }

    /// <summary>
    /// Sends one request and reads one response, retrying once after a broken connection.
    /// </summary>
    /// <param name="request">Request line.</param>
    /// <param name="timeoutMs">Timeout for this request in milliseconds.</param>
    /// <param name="response">Response line.</param>
    /// <param name="error">Error text when both attempts fail.</param>
    /// <returns><c>true</c> when a response was read.</returns>
    private bool TryExchangeLocked(string request, int timeoutMs, out string response, out string? error)
    {
        response = string.Empty;
        error = null;

        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (!EnsureConnectedLocked(out string connectError))
            {
                error = connectError;
                return false;
            }

            if (!_supportsUsbIp)
            {
                error = LinuxHelperProtocol.UsbIpUnsupportedDetail;
                return false;
            }

            try
            {
                _socket!.SendTimeout = timeoutMs;
                _socket.ReceiveTimeout = timeoutMs;
                _writer!.WriteLine(request);
                string? line = _reader!.ReadLine();
                if (line is null)
                {
                    throw new IOException("helper closed the connection");
                }

                response = line;
                error = null;
                return true;
            }
            catch (Exception ex) when (ex is SocketException or IOException or ObjectDisposedException)
            {
                error = ex.Message;
                CloseLocked();
            }
        }

        return false;
    }

    /// <summary>
    /// Connects if needed while the caller holds <see cref="_sync"/>.
    /// </summary>
    /// <param name="error">Error text when the connection fails.</param>
    /// <returns><c>true</c> when connected.</returns>
    private bool EnsureConnectedLocked(out string error)
    {
        if (_socket is not null)
        {
            error = string.Empty;
            return true;
        }

        return ConnectLocked(out error);
    }

    /// <summary>
    /// Closes the current connection while the caller holds <see cref="_sync"/>.
    /// </summary>
    private void CloseLocked()
    {
        _writer?.Dispose();
        _reader?.Dispose();
        _stream?.Dispose();
        _socket?.Dispose();
        _writer = null;
        _reader = null;
        _stream = null;
        _socket = null;
        _supportsUsbIp = false;
    }
}