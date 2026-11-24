using System.Net.Sockets;
using DualSenseClient.Core.Linux;
using DualSenseClient.HidHide;

namespace DualSenseClient.Tests.Core.Linux;

/// <summary>
/// Tests of the Linux helper availability check.
/// </summary>
[TestFixture]
[Platform("Linux")]
public sealed class LinuxHelperAccessTests
{
    /// <summary>
    /// Temporary directory for the socket and group file.
    /// </summary>
    private string _tempDir = null!;

    /// <summary>
    /// Bound socket listener, kept alive so the socket file exists during the check.
    /// </summary>
    private Socket? _socket;

    /// <summary>
    /// Creates an isolated directory.
    /// </summary>
    [SetUp]
    public void Setup()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"LinuxHelperAccessTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    /// <summary>
    /// Removes the temporary directory.
    /// </summary>
    [TearDown]
    public void TearDown()
    {
        _socket?.Dispose();
        _socket = null;
        try
        {
            Directory.Delete(_tempDir, true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    /// <summary>
    /// A missing socket means the helper is unavailable even with the group.
    /// </summary>
    [Test]
    public void Check_MissingSocket_ReturnsFalse()
    {
        string groupFile = WriteGroupFile("dualsenseclient:x:4242:\n");
        LinuxHelperAccess access = CreateAccess(Path.Combine(_tempDir, "missing.sock"), groupFile, 4242);

        Assert.That(access.Check(), Is.False);
    }

    /// <summary>
    /// A missing group means the helper is unavailable even with the socket.
    /// </summary>
    [Test]
    public void Check_MissingGroup_ReturnsFalse()
    {
        string socketPath = WriteSocketFile();
        string groupFile = WriteGroupFile("root:x:0:\n");
        LinuxHelperAccess access = CreateAccess(socketPath, groupFile, 4242);

        Assert.That(access.Check(), Is.False);
    }

    /// <summary>
    /// The setgid launcher makes the group the effective GID.
    /// </summary>
    [Test]
    public void Check_EffectiveGidMatches_ReturnsTrue()
    {
        string socketPath = WriteSocketFile();
        string groupFile = WriteGroupFile("dualsenseclient:x:4242:\n");
        LinuxHelperAccess access = CreateAccess(socketPath, groupFile, 4242);

        Assert.That(access.Check(), Is.True);
    }

    /// <summary>
    /// A supplementary group membership alone does not grant access; only the effective GID counts.
    /// </summary>
    [Test]
    public void Check_SupplementaryGroupOnly_ReturnsFalse()
    {
        string socketPath = WriteSocketFile();
        string groupFile = WriteGroupFile("dualsenseclient:x:4242:\n");
        LinuxHelperAccess access = CreateAccess(socketPath, groupFile, 1000);

        Assert.That(access.Check(), Is.False);
    }

    /// <summary>
    /// An unrelated process cannot use the helper.
    /// </summary>
    [Test]
    public void Check_NoGroupMembership_ReturnsFalse()
    {
        string socketPath = WriteSocketFile();
        string groupFile = WriteGroupFile("dualsenseclient:x:4242:\n");
        LinuxHelperAccess access = CreateAccess(socketPath, groupFile, 1000);

        Assert.That(access.Check(), Is.False);
    }

    /// <summary>
    /// Both helper-access policies resolve the same group name.
    /// </summary>
    [Test]
    public void HidingOptions_GroupName_MatchesHelperProtocol()
    {
        LinuxHidingOptions options = new LinuxHidingOptions();

        Assert.That(options.GroupName, Is.EqualTo(LinuxHelperProtocol.GroupName));
    }

    /// <summary>
    /// Creates the access check with injected process values.
    /// </summary>
    private static LinuxHelperAccess CreateAccess(string socketPath, string groupFile, uint effectiveGid)
        => new LinuxHelperAccess(socketPath, groupFile, "dualsenseclient", () => effectiveGid);

    /// <summary>
    /// Creates a real bound Unix socket, kept listening until teardown.
    /// </summary>
    private string WriteSocketFile()
    {
        string path = Path.Combine(_tempDir, "helper.sock");
        _socket?.Dispose();
        _socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        _socket.Bind(new UnixDomainSocketEndPoint(path));
        _socket.Listen(1);
        return path;
    }

    /// <summary>
    /// Writes a temporary group file.
    /// </summary>
    private string WriteGroupFile(string content)
    {
        string path = Path.Combine(_tempDir, "group");
        File.WriteAllText(path, content);
        return path;
    }
}