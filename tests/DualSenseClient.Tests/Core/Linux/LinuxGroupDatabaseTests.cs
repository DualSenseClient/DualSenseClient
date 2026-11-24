using DualSenseClient.Core.Linux;

namespace DualSenseClient.Tests.Core.Linux;

/// <summary>
/// Tests of the Linux group database lookup.
/// </summary>
[TestFixture]
public sealed class LinuxGroupDatabaseTests
{
    /// <summary>
    /// Temporary group file directory.
    /// </summary>
    private string _tempDir = null!;

    /// <summary>
    /// Creates an isolated directory.
    /// </summary>
    [SetUp]
    public void Setup()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"LinuxGroupDatabaseTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    /// <summary>
    /// Removes the temporary directory.
    /// </summary>
    [TearDown]
    public void TearDown()
    {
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
    /// A matching group returns its GID.
    /// </summary>
    [Test]
    public void TryGetGid_ExistingGroup_ReturnsGid()
    {
        string path = WriteGroupFile("root:x:0:\ndualsenseclient:x:4242:\n");

        Assert.That(LinuxGroupDatabase.TryGetGid(path, "dualsenseclient", out uint gid), Is.True);
        Assert.That(gid, Is.EqualTo(4242));
    }

    /// <summary>
    /// A missing group is a miss.
    /// </summary>
    [Test]
    public void TryGetGid_MissingGroup_ReturnsFalse()
    {
        string path = WriteGroupFile("root:x:0:\n");

        Assert.That(LinuxGroupDatabase.TryGetGid(path, "dualsenseclient", out uint gid), Is.False);
        Assert.That(gid, Is.Zero);
    }

    /// <summary>
    /// A malformed matching line is a miss.
    /// </summary>
    [Test]
    public void TryGetGid_MalformedMatchingLine_ReturnsFalse()
    {
        string path = WriteGroupFile("dualsenseclient:x:not-a-number:\n");

        Assert.That(LinuxGroupDatabase.TryGetGid(path, "dualsenseclient", out uint gid), Is.False);
        Assert.That(gid, Is.Zero);
    }

    /// <summary>
    /// The first matching line wins.
    /// </summary>
    [Test]
    public void TryGetGid_DuplicateGroup_ReturnsFirstGid()
    {
        string path = WriteGroupFile("dualsenseclient:x:1111:\ndualsenseclient:x:2222:\n");

        Assert.That(LinuxGroupDatabase.TryGetGid(path, "dualsenseclient", out uint gid), Is.True);
        Assert.That(gid, Is.EqualTo(1111));
    }

    /// <summary>
    /// Group names are matched exactly.
    /// </summary>
    [Test]
    public void TryGetGid_NameMustMatchExactly()
    {
        string path = WriteGroupFile("dualsenseclient-extra:x:4242:\n");

        Assert.That(LinuxGroupDatabase.TryGetGid(path, "dualsenseclient", out _), Is.False);
    }

    /// <summary>
    /// An unreadable path is a miss.
    /// </summary>
    [Test]
    public void TryGetGid_MissingFile_ReturnsFalse()
    {
        string path = Path.Combine(_tempDir, "missing");

        Assert.That(LinuxGroupDatabase.TryGetGid(path, "dualsenseclient", out _), Is.False);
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