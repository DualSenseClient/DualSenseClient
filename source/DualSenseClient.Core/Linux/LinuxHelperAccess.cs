using System.Runtime.InteropServices;

namespace DualSenseClient.Core.Linux;

/// <summary>
/// Checks whether the current process can use the privileged Linux helper.
/// </summary>
public sealed class LinuxHelperAccess
{
    /// <summary>
    /// Helper socket path.
    /// </summary>
    private readonly string _socketPath;

    /// <summary>
    /// Group database path.
    /// </summary>
    private readonly string _groupFile;

    /// <summary>
    /// Group that owns the helper socket.
    /// </summary>
    private readonly string _groupName;

    /// <summary>
    /// Supplies the process's effective GID.
    /// </summary>
    private readonly Func<uint> _effectiveGid;

    /// <summary>
    /// Creates an access check with injectable process values.
    /// </summary>
    /// <param name="socketPath">Helper socket path.</param>
    /// <param name="groupFile">Group database path.</param>
    /// <param name="groupName">Group that owns the socket.</param>
    /// <param name="effectiveGid">Supplies the effective GID.</param>
    internal LinuxHelperAccess(string socketPath, string groupFile, string groupName,
        Func<uint> effectiveGid)
    {
        _socketPath = socketPath;
        _groupFile = groupFile;
        _groupName = groupName;
        _effectiveGid = effectiveGid;
    }

    /// <summary>
    /// Whether the current process is on Linux, the helper socket exists, and the
    /// process effective GID matches the helper group.
    /// </summary>
    public static bool IsAvailable
    {
        get
        {
            if (!OperatingSystem.IsLinux())
            {
                return false;
            }

            LinuxHelperAccess access = new LinuxHelperAccess(
                LinuxHelperProtocol.DefaultSocketPath,
                "/etc/group",
                LinuxHelperProtocol.GroupName,
                GetEffectiveGid);
            return access.Check();
        }
    }

    /// <summary>
    /// Performs the availability check.
    /// </summary>
    /// <returns><c>true</c> when the socket exists and the effective GID matches the helper group.</returns>
    internal bool Check()
    {
        if (!OperatingSystem.IsLinux())
        {
            return false;
        }

        if (!File.Exists(_socketPath))
        {
            return false;
        }

        if (!LinuxGroupDatabase.TryGetGid(_groupFile, _groupName, out uint helperGid))
        {
            return false;
        }

        return _effectiveGid() == helperGid;
    }

    /// <summary>
    /// Reads the process's effective GID.
    /// </summary>
    /// <returns>The effective GID.</returns>
    private static uint GetEffectiveGid() => GetEgid();

    /// <summary>
    /// Native libc entry point for the effective group ID.
    /// </summary>
    /// <returns>The effective GID.</returns>
    [DllImport("libc", EntryPoint = "getegid", SetLastError = false)]
    private static extern uint GetEgid();
}