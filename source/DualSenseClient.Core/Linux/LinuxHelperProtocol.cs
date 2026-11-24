using System.Globalization;

namespace DualSenseClient.Core.Linux;

/// <summary>
/// Line protocol shared by the DualSense Client and the Linux helper.
/// </summary>
public static class LinuxHelperProtocol
{
    /// <summary>
    /// Protocol version supported by this client.
    /// </summary>
    public const int Version = 1;

    /// <summary>
    /// Default helper socket path.
    /// </summary>
    public const string DefaultSocketPath = "/run/dualsenseclient/helper.sock";

    /// <summary>
    /// Group that owns the helper socket and grants helper access.
    /// </summary>
    public const string GroupName = "dualsenseclient";

    /// <summary>
    /// Detail reported when the helper cannot perform USB/IP attachment: either the
    /// helper predates USB/IP support or the <c>usbip</c> tool is missing on the host.
    /// </summary>
    public const string UsbIpUnsupportedDetail = "The Linux helper cannot perform USB/IP attachment "
                                                 + "(the helper is outdated or the usbip tool is missing); update the helper and install the usbip package for your distribution.";

    /// <summary>
    /// Builds the handshake request.
    /// </summary>
    /// <returns>The request line.</returns>
    public static string HelloRequest() => "HELLO " + Version.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Builds a USB/IP attach request.
    /// </summary>
    /// <param name="host">USB/IP server host.</param>
    /// <param name="port">USB/IP server TCP port.</param>
    /// <param name="busId">Exported device bus id.</param>
    /// <returns>The request line.</returns>
    public static string UsbIpAttachRequest(string host, int port, string busId) => $"USBIP ATTACH {host} {port} {busId}";

    /// <summary>
    /// Builds a USB/IP detach request.
    /// </summary>
    /// <param name="host">USB/IP server host.</param>
    /// <param name="port">USB/IP server TCP port.</param>
    /// <param name="busId">Exported device bus id.</param>
    /// <returns>The request line.</returns>
    public static string UsbIpDetachRequest(string host, int port, string busId) => $"USBIP DETACH {host} {port} {busId}";

    /// <summary>
    /// Parses a handshake response of the form
    /// <c>OK &lt;protocol&gt; &lt;helper-version&gt; ...</c>.
    /// </summary>
    /// <param name="line">Response line.</param>
    /// <param name="protocolVersion">Parsed protocol version.</param>
    /// <param name="helperVersion">Parsed helper version.</param>
    /// <param name="supportsUsbIp">Whether the <c>usbip=1</c> capability is present.</param>
    /// <returns><c>true</c> when the line is a valid success response; otherwise <c>false</c>.</returns>
    public static bool TryParseHelloResponse(string line, out int protocolVersion, out string helperVersion,
        out bool supportsUsbIp)
    {
        protocolVersion = 0;
        helperVersion = string.Empty;
        supportsUsbIp = false;

        string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3 || !string.Equals(parts[0], "OK", StringComparison.Ordinal))
        {
            return false;
        }

        if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
        {
            return false;
        }

        protocolVersion = parsed;
        helperVersion = parts[2];
        foreach (string part in parts)
        {
            if (string.Equals(part, "usbip=1", StringComparison.Ordinal))
            {
                supportsUsbIp = true;
                break;
            }
        }

        return true;
    }

    /// <summary>
    /// Parses an <c>OK &lt;port&gt;</c>, <c>OK unknown</c>, or <c>ERR ...</c> attach
    /// response.
    /// </summary>
    /// <param name="line">Response line.</param>
    /// <param name="vhciPort">Parsed vhci port, or <c>null</c> when unknown.</param>
    /// <param name="error">Error text for a failed response, otherwise empty.</param>
    /// <returns><c>true</c> for an <c>OK</c> response; otherwise <c>false</c>.</returns>
    public static bool TryParseUsbIpAttachResponse(string line, out int? vhciPort, out string error)
    {
        vhciPort = null;
        error = string.Empty;

        string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 1 && string.Equals(parts[0], "OK", StringComparison.Ordinal))
        {
            if (parts.Length >= 2
                && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)
                && parsed >= 0)
            {
                vhciPort = parsed;
            }

            return true;
        }

        return TryParseCommandResponse(line, out error);
    }

    /// <summary>
    /// Parses an <c>OK</c> or <c>ERR &lt;message&gt;</c> command response.
    /// </summary>
    /// <param name="line">Response line.</param>
    /// <param name="error">Error text for an <c>ERR</c> response, otherwise empty.</param>
    /// <returns><c>true</c> for <c>OK</c>; otherwise <c>false</c>.</returns>
    public static bool TryParseCommandResponse(string line, out string error)
    {
        error = string.Empty;

        if (string.Equals(line, "OK", StringComparison.Ordinal))
        {
            return true;
        }

        if (line.StartsWith("ERR ", StringComparison.Ordinal))
        {
            error = line[4..];
        }
        else if (string.Equals(line, "ERR", StringComparison.Ordinal))
        {
            error = "ERR";
        }
        else
        {
            error = "unexpected response: " + line;
        }

        return false;
    }

    /// <summary>
    /// Whether a host is one of the loopback addresses accepted by the helper.
    /// </summary>
    /// <param name="host">Host to check.</param>
    /// <returns><c>true</c> for <c>127.0.0.1</c> and <c>::1</c>; otherwise <c>false</c>.</returns>
    public static bool IsLoopbackHost(string host)
    {
        return string.Equals(host, "127.0.0.1", StringComparison.Ordinal)
               || string.Equals(host, "::1", StringComparison.Ordinal);
    }

    /// <summary>
    /// Whether a bus id has the helper's numeric <c>&lt;bus&gt;-&lt;port&gt;</c> shape.
    /// </summary>
    /// <param name="busId">Bus id to check.</param>
    /// <returns><c>true</c> when both sides are 1-5 digits; otherwise <c>false</c>.</returns>
    public static bool IsValidBusId(string busId)
    {
        if (string.IsNullOrEmpty(busId))
        {
            return false;
        }

        string[] parts = busId.Split('-');
        if (parts.Length != 2 || parts[0].Length is 0 or > 5 || parts[1].Length is 0 or > 5)
        {
            return false;
        }

        foreach (string part in parts)
        {
            foreach (char character in part)
            {
                if (character is < '0' or > '9')
                {
                    return false;
                }
            }
        }

        return true;
    }
}