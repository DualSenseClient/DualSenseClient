using System.Buffers.Binary;
using DualSenseClient.Controllers.DualSense.Dongle;

namespace DualSenseClient.Tests.Controllers.DualSense.Dongle;

[TestFixture]
public class DongleFirmwareServiceTests
{
    private string _tempDir = null!;

    [SetUp]
    public void SetUp()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"DongleFirmwareServiceTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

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

    [Test]
    public void TryReadBootloaderVolume_Rp2350Info_ParsesModelBoardAndRoot()
    {
        string root = Path.Combine(_tempDir, "RP2350");
        Directory.CreateDirectory(root);
        File.WriteAllText(
            Path.Combine(root, "INFO_UF2.TXT"),
            "UF2 Bootloader v1.0\nModel: Raspberry Pi RP2350\nBoard-ID: RP2350\n");

        DongleBootloaderVolume? volume = DongleFirmwareService.TryReadBootloaderVolume(root);

        Assert.Multiple(() =>
        {
            Assert.That(volume, Is.Not.Null);
            Assert.That(volume!.RootPath, Is.EqualTo(Path.GetFullPath(root)));
            Assert.That(volume.Model, Is.EqualTo("Raspberry Pi RP2350"));
            Assert.That(volume.BoardId, Is.EqualTo("RP2350"));
            Assert.That(volume.Board, Is.EqualTo(DongleBootloaderBoard.Rp2350));
        });
    }

    [Test]
    public void TryReadBootloaderVolume_Rp2040Info_ParsesBoard()
    {
        string root = Path.Combine(_tempDir, "RPI-RP2");
        Directory.CreateDirectory(root);
        File.WriteAllText(
            Path.Combine(root, "INFO_UF2.TXT"),
            "UF2 Bootloader v3.0\nModel: Raspberry Pi RP2\nBoard-ID: RPI-RP2\n");

        DongleBootloaderVolume? volume = DongleFirmwareService.TryReadBootloaderVolume(root);

        Assert.Multiple(() =>
        {
            Assert.That(volume, Is.Not.Null);
            Assert.That(volume!.Board, Is.EqualTo(DongleBootloaderBoard.Rp2040));
        });
    }

    [Test]
    public void TryReadBootloaderVolume_NoInfoFile_ReturnsNull()
    {
        string root = Path.Combine(_tempDir, "not-a-bootloader");
        Directory.CreateDirectory(root);

        DongleBootloaderVolume? volume = DongleFirmwareService.TryReadBootloaderVolume(root);

        Assert.That(volume, Is.Null);
    }

    [Test]
    public void FindBootloaderVolumes_CandidateRoots_ReturnsOnlyBootloaderDirectories()
    {
        string bootloader = Path.Combine(_tempDir, "RP2350");
        string other = Path.Combine(_tempDir, "other");
        Directory.CreateDirectory(bootloader);
        Directory.CreateDirectory(other);
        File.WriteAllText(
            Path.Combine(bootloader, "INFO_UF2.TXT"),
            "Model: Raspberry Pi RP2350\nBoard-ID: RP2350\n");

        IReadOnlyList<DongleBootloaderVolume> volumes =
            new DongleFirmwareService().FindBootloaderVolumes([bootloader, other]);

        Assert.Multiple(() =>
        {
            Assert.That(volumes, Has.Count.EqualTo(1));
            Assert.That(volumes[0].RootPath, Is.EqualTo(Path.GetFullPath(bootloader)));
        });
    }

    [Test]
    public void ValidateUf2_Rp2350FamilyForRp2350Volume_IsValid()
    {
        string path = WriteUf2("firmware.uf2", 0xE48BFF59u);

        DongleFirmwareValidationResult result =
            new DongleFirmwareService().ValidateUf2(path, Volume(DongleBootloaderBoard.Rp2350));

        Assert.Multiple(() =>
        {
            Assert.That(result.IsValid, Is.True);
            Assert.That(result.Error, Is.EqualTo(DongleFirmwareError.None));
        });
    }

    [Test]
    public void ValidateUf2_AbsoluteFamilyForRp2350Volume_IsValid()
    {
        string path = WriteUf2("absolute.uf2", 0xE48BFF57u);

        DongleFirmwareValidationResult result =
            new DongleFirmwareService().ValidateUf2(path, Volume(DongleBootloaderBoard.Rp2350));

        Assert.That(result.IsValid, Is.True);
    }

    [Test]
    public void ValidateUf2_Rp2040FamilyForRp2350Volume_ReturnsBoardMismatch()
    {
        string path = WriteUf2("rp2040.uf2", 0xE48BFF56u);

        DongleFirmwareValidationResult result =
            new DongleFirmwareService().ValidateUf2(path, Volume(DongleBootloaderBoard.Rp2350));

        Assert.Multiple(() =>
        {
            Assert.That(result.IsValid, Is.False);
            Assert.That(result.Error, Is.EqualTo(DongleFirmwareError.BoardMismatch));
        });
    }

    [Test]
    public void ValidateUf2_ContainerFirstBlockThenFamilyBlock_IsValid()
    {
        string path = Path.Combine(_tempDir, "ds5-bridge.uf2");
        byte[] data = new byte[1024];
        WriteBlock(data.AsSpan(0, 512), 0x0000A000u, 0xE48BFF57u, 0x10FFFF00u);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(24, 4), 2u);
        data.AsSpan(32, 256).Fill(0xEF);
        WriteBlock(data.AsSpan(512, 512), 0x00002000u, 0xE48BFF59u, 0x10000000u);
        File.WriteAllBytes(path, data);

        DongleFirmwareValidationResult result =
            new DongleFirmwareService().ValidateUf2(path, Volume(DongleBootloaderBoard.Rp2350));

        Assert.That(result.IsValid, Is.True);
    }

    [Test]
    public void ValidateUf2_BadMagic_ReturnsInvalidUf2File()
    {
        string path = Path.Combine(_tempDir, "bad.uf2");
        File.WriteAllBytes(path, new byte[512]);

        DongleFirmwareValidationResult result =
            new DongleFirmwareService().ValidateUf2(path, Volume(DongleBootloaderBoard.Rp2350));

        Assert.Multiple(() =>
        {
            Assert.That(result.IsValid, Is.False);
            Assert.That(result.Error, Is.EqualTo(DongleFirmwareError.InvalidUf2File));
        });
    }

    [Test]
    public void ValidateUf2_TruncatedFile_ReturnsInvalidUf2File()
    {
        string path = Path.Combine(_tempDir, "truncated.uf2");
        File.WriteAllBytes(path, new byte[300]);

        DongleFirmwareValidationResult result =
            new DongleFirmwareService().ValidateUf2(path, Volume(DongleBootloaderBoard.Rp2350));

        Assert.That(result.Error, Is.EqualTo(DongleFirmwareError.InvalidUf2File));
    }

    [Test]
    public void ValidateUf2_WrongExtension_ReturnsNotUf2File()
    {
        string path = Path.Combine(_tempDir, "firmware.bin");
        File.WriteAllBytes(path, new byte[512]);

        DongleFirmwareValidationResult result =
            new DongleFirmwareService().ValidateUf2(path, Volume(DongleBootloaderBoard.Rp2350));

        Assert.That(result.Error, Is.EqualTo(DongleFirmwareError.NotUf2File));
    }

    [Test]
    public void ValidateUf2_UnsupportedFamily_ReturnsUnsupportedFamily()
    {
        string path = WriteUf2("cyw43.uf2", 0xE48BFF55u);

        DongleFirmwareValidationResult result =
            new DongleFirmwareService().ValidateUf2(path, Volume(DongleBootloaderBoard.Unknown));

        Assert.Multiple(() =>
        {
            Assert.That(result.IsValid, Is.False);
            Assert.That(result.Error, Is.EqualTo(DongleFirmwareError.UnsupportedFamily));
        });
    }

    [Test]
    public void ValidateUf2_MissingFile_ReturnsFileNotFound()
    {
        DongleFirmwareValidationResult result =
            new DongleFirmwareService().ValidateUf2(
                Path.Combine(_tempDir, "missing.uf2"),
                Volume(DongleBootloaderBoard.Rp2350));

        Assert.That(result.Error, Is.EqualTo(DongleFirmwareError.FileNotFound));
    }

    [Test]
    public async Task InstallAsync_ValidFile_CopiesToVolumeRoot()
    {
        string volumeRoot = Path.Combine(_tempDir, "bootloader");
        Directory.CreateDirectory(volumeRoot);
        File.WriteAllText(
            Path.Combine(volumeRoot, "INFO_UF2.TXT"),
            "Model: Raspberry Pi RP2350\nBoard-ID: RP2350\n");
        DongleBootloaderVolume volume = DongleFirmwareService.TryReadBootloaderVolume(volumeRoot)!;
        string source = WriteUf2("firmware.uf2", 0xE48BFF59u);
        byte[] expected = File.ReadAllBytes(source);

        DongleFirmwareInstallResult result =
            await new DongleFirmwareService().InstallAsync(source, volume);

        string destination = Path.Combine(volumeRoot, "firmware.uf2");
        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(result.Error, Is.EqualTo(DongleFirmwareError.None));
            Assert.That(File.Exists(destination), Is.True);
            Assert.That(File.ReadAllBytes(destination), Is.EqualTo(expected));
            Assert.That(File.Exists(source), Is.True);
        });
    }

    [Test]
    public async Task InstallAsync_ValidFile_ReportsCompleteProgress()
    {
        string volumeRoot = Path.Combine(_tempDir, "bootloader");
        Directory.CreateDirectory(volumeRoot);
        File.WriteAllText(
            Path.Combine(volumeRoot, "INFO_UF2.TXT"),
            "Model: Raspberry Pi RP2350\nBoard-ID: RP2350\n");
        DongleBootloaderVolume volume = DongleFirmwareService.TryReadBootloaderVolume(volumeRoot)!;
        string source = WriteUf2("progress.uf2", 0xE48BFF59u);
        RecordingProgress progress = new RecordingProgress();

        await new DongleFirmwareService().InstallAsync(source, volume, progress);

        Assert.Multiple(() =>
        {
            Assert.That(progress.Values, Is.Not.Empty);
            Assert.That(progress.Values[^1], Is.EqualTo(1.0).Within(0.0001));
        });
    }

    [Test]
    public async Task InstallAsync_InvalidFile_DoesNotCreateDestination()
    {
        string volumeRoot = Path.Combine(_tempDir, "bootloader");
        Directory.CreateDirectory(volumeRoot);
        File.WriteAllText(
            Path.Combine(volumeRoot, "INFO_UF2.TXT"),
            "Model: Raspberry Pi RP2350\nBoard-ID: RP2350\n");
        DongleBootloaderVolume volume = DongleFirmwareService.TryReadBootloaderVolume(volumeRoot)!;
        string source = Path.Combine(_tempDir, "bad.uf2");
        File.WriteAllBytes(source, new byte[512]);

        DongleFirmwareInstallResult result =
            await new DongleFirmwareService().InstallAsync(source, volume);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.Error, Is.EqualTo(DongleFirmwareError.InvalidUf2File));
            Assert.That(File.Exists(Path.Combine(volumeRoot, "bad.uf2")), Is.False);
        });
    }

    [Test]
    public async Task InstallAsync_MissingVolume_ReturnsDestinationUnavailable()
    {
        DongleBootloaderVolume volume = new DongleBootloaderVolume(Path.Combine(_tempDir, "missing"), "missing", null, null, DongleBootloaderBoard.Rp2350);
        string source = WriteUf2("firmware.uf2", 0xE48BFF59u);

        DongleFirmwareInstallResult result =
            await new DongleFirmwareService().InstallAsync(source, volume);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.Error, Is.EqualTo(DongleFirmwareError.DestinationUnavailable));
        });
    }

    [Test]
    public async Task InstallAsync_DestinationBlockedByDirectory_ReturnsCopyFailed()
    {
        string volumeRoot = Path.Combine(_tempDir, "bootloader");
        Directory.CreateDirectory(volumeRoot);
        File.WriteAllText(
            Path.Combine(volumeRoot, "INFO_UF2.TXT"),
            "Model: Raspberry Pi RP2350\nBoard-ID: RP2350\n");
        Directory.CreateDirectory(Path.Combine(volumeRoot, "firmware.uf2"));
        DongleBootloaderVolume volume = DongleFirmwareService.TryReadBootloaderVolume(volumeRoot)!;
        string source = WriteUf2("firmware.uf2", 0xE48BFF59u);

        DongleFirmwareInstallResult result =
            await new DongleFirmwareService().InstallAsync(source, volume);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.Error, Is.EqualTo(DongleFirmwareError.CopyFailed));
        });
    }

    [Test]
    public void ValidateUf2_LaterBlockCorrupted_ReturnsInvalidUf2File()
    {
        string path = Path.Combine(_tempDir, "later-corrupt.uf2");
        byte[] data = new byte[1024];
        WriteBlock(data.AsSpan(0, 512), 0x00002000u, 0xE48BFF59u, 0x10000000u, 0u, 2u);
        File.WriteAllBytes(path, data);

        DongleFirmwareValidationResult result =
            new DongleFirmwareService().ValidateUf2(path, Volume(DongleBootloaderBoard.Rp2350));

        Assert.Multiple(() =>
        {
            Assert.That(result.IsValid, Is.False);
            Assert.That(result.Error, Is.EqualTo(DongleFirmwareError.InvalidUf2File));
        });
    }

    [Test]
    public void ValidateUf2_MissingFinalBlock_ReturnsInvalidUf2File()
    {
        string path = Path.Combine(_tempDir, "missing-block.uf2");
        byte[] data = new byte[512];
        WriteBlock(data.AsSpan(0, 512), 0x00002000u, 0xE48BFF59u, 0x10000000u, 0u, 2u);
        File.WriteAllBytes(path, data);

        DongleFirmwareValidationResult result =
            new DongleFirmwareService().ValidateUf2(path, Volume(DongleBootloaderBoard.Rp2350));

        Assert.Multiple(() =>
        {
            Assert.That(result.IsValid, Is.False);
            Assert.That(result.Error, Is.EqualTo(DongleFirmwareError.InvalidUf2File));
        });
    }

    [Test]
    public void ValidateUf2_PicotoolHeaderOnly_ReturnsInvalidUf2File()
    {
        string path = Path.Combine(_tempDir, "header-only.uf2");
        byte[] data = new byte[512];
        WriteBlock(data.AsSpan(0, 512), 0x0000A000u, 0xE48BFF57u, 0x10FFFF00u, 0u, 2u);
        data.AsSpan(32, 256).Fill(0xEF);
        File.WriteAllBytes(path, data);

        DongleFirmwareValidationResult result =
            new DongleFirmwareService().ValidateUf2(path, Volume(DongleBootloaderBoard.Rp2350));

        Assert.That(result.Error, Is.EqualTo(DongleFirmwareError.InvalidUf2File));
    }

    [Test]
    public void ValidateUf2_FileContainerOnly_ReturnsInvalidUf2File()
    {
        string path = Path.Combine(_tempDir, "container-only.uf2");
        byte[] data = new byte[512];
        WriteBlock(data.AsSpan(0, 512), 0x00003000u, 0xE48BFF59u, 0x10000000u);
        File.WriteAllBytes(path, data);

        DongleFirmwareValidationResult result =
            new DongleFirmwareService().ValidateUf2(path, Volume(DongleBootloaderBoard.Rp2350));

        Assert.That(result.Error, Is.EqualTo(DongleFirmwareError.InvalidUf2File));
    }

    [Test]
    public void ValidateUf2_PicotoolHeaderThenRp2040FamilyOnRp2350_ReturnsBoardMismatch()
    {
        string path = Path.Combine(_tempDir, "header-rp2040.uf2");
        byte[] data = new byte[1024];
        WriteBlock(data.AsSpan(0, 512), 0x0000A000u, 0xE48BFF57u, 0x10FFFF00u, 0u, 2u);
        data.AsSpan(32, 256).Fill(0xEF);
        WriteBlock(data.AsSpan(512, 512), 0x00002000u, 0xE48BFF56u, 0x10000000u);
        File.WriteAllBytes(path, data);

        DongleFirmwareValidationResult result =
            new DongleFirmwareService().ValidateUf2(path, Volume(DongleBootloaderBoard.Rp2350));

        Assert.Multiple(() =>
        {
            Assert.That(result.IsValid, Is.False);
            Assert.That(result.Error, Is.EqualTo(DongleFirmwareError.BoardMismatch));
        });
    }

    [Test]
    public void ValidateUf2_FileContainerThenRp2350Family_IsValid()
    {
        string path = Path.Combine(_tempDir, "container-then-image.uf2");
        byte[] data = new byte[1024];
        WriteBlock(data.AsSpan(0, 512), 0x00003000u, 0x12345678u, 0x10000000u, 0u, 2u);
        WriteBlock(data.AsSpan(512, 512), 0x00002000u, 0xE48BFF59u, 0x10000000u);
        File.WriteAllBytes(path, data);

        DongleFirmwareValidationResult result =
            new DongleFirmwareService().ValidateUf2(path, Volume(DongleBootloaderBoard.Rp2350));

        Assert.That(result.IsValid, Is.True);
    }

    [Test]
    public async Task InstallAsync_Rp2040OnRp2350_DoesNotCreateDestination()
    {
        string volumeRoot = Path.Combine(_tempDir, "bootloader");
        Directory.CreateDirectory(volumeRoot);
        File.WriteAllText(
            Path.Combine(volumeRoot, "INFO_UF2.TXT"),
            "Model: Raspberry Pi RP2350\nBoard-ID: RP2350\n");
        DongleBootloaderVolume volume = DongleFirmwareService.TryReadBootloaderVolume(volumeRoot)!;
        string source = WriteUf2("rp2040.uf2", 0xE48BFF56u);

        DongleFirmwareInstallResult result =
            await new DongleFirmwareService().InstallAsync(source, volume);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.Error, Is.EqualTo(DongleFirmwareError.BoardMismatch));
            Assert.That(File.Exists(Path.Combine(volumeRoot, "rp2040.uf2")), Is.False);
        });
    }

    [Test]
    public void IsCopySuccessfulAfterFailure_AllBytesAndVolumeGone_ReturnsTrue() =>
        Assert.That(DongleFirmwareService.IsCopySuccessfulAfterFailure(100, 100, true), Is.True);

    [Test]
    public void IsCopySuccessfulAfterFailure_AllBytesAndVolumeStillMounted_ReturnsFalse() =>
        Assert.That(DongleFirmwareService.IsCopySuccessfulAfterFailure(100, 100, false), Is.False);

    [Test]
    public void IsCopySuccessfulAfterFailure_PartialBytes_ReturnsFalse() =>
        Assert.That(DongleFirmwareService.IsCopySuccessfulAfterFailure(100, 50, true), Is.False);

    [Test]
    public void ShouldProbeDrive_WindowsNetwork_ReturnsFalse() => Assert.That(DongleFirmwareService.ShouldProbeDrive(DriveType.Network, true), Is.False);

    [Test]
    public void ShouldProbeDrive_WindowsRemovable_ReturnsTrue() => Assert.That(DongleFirmwareService.ShouldProbeDrive(DriveType.Removable, true), Is.True);

    [Test]
    public void ShouldProbeDrive_LinuxNetwork_ReturnsTrue() => Assert.That(DongleFirmwareService.ShouldProbeDrive(DriveType.Network, false), Is.True);

    private static DongleBootloaderVolume Volume(DongleBootloaderBoard board) => new DongleBootloaderVolume(Path.GetTempPath(), "test", null, null, board);

    private string WriteUf2(string name, uint family)
    {
        string path = Path.Combine(_tempDir, name);
        byte[] data = new byte[512];
        WriteBlock(data.AsSpan(0, 512), 0x00002000u, family, 0x10000000u);
        File.WriteAllBytes(path, data);
        return path;
    }

    private static void WriteBlock(
        Span<byte> block,
        uint flags,
        uint family,
        uint target,
        uint blockNo = 0,
        uint numBlocks = 1,
        uint payloadSize = 256)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(block[0..], 0x0A324655u);
        BinaryPrimitives.WriteUInt32LittleEndian(block[4..], 0x9E5D5157u);
        BinaryPrimitives.WriteUInt32LittleEndian(block[8..], flags);
        BinaryPrimitives.WriteUInt32LittleEndian(block[12..], target);
        BinaryPrimitives.WriteUInt32LittleEndian(block[16..], payloadSize);
        BinaryPrimitives.WriteUInt32LittleEndian(block[20..], blockNo);
        BinaryPrimitives.WriteUInt32LittleEndian(block[24..], numBlocks);
        BinaryPrimitives.WriteUInt32LittleEndian(block[28..], family);
        BinaryPrimitives.WriteUInt32LittleEndian(block[508..], 0x0AB16F30u);
    }

    private sealed class RecordingProgress : IProgress<double>
    {
        public List<double> Values { get; } = [];

        public void Report(double value) => Values.Add(value);
    }
}