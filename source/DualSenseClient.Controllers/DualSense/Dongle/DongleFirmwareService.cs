using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using DualSenseClient.Logging;

namespace DualSenseClient.Controllers.DualSense.Dongle;

/// <summary>
/// Chip family reported by a mounted RP2 UF2 bootloader.
/// </summary>
public enum DongleBootloaderBoard
{
    /// <summary>
    /// Unrecognized or white-labelled RP2 board.
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// RP2040-based board such as the Pico or Pico W.
    /// </summary>
    Rp2040 = 1,

    /// <summary>
    /// RP2350-based board such as the Pico 2 W or RP2350B.
    /// </summary>
    Rp2350 = 2
}

/// <summary>
/// A mounted RP2 UF2 bootloader volume that can receive a `.uf2` firmware file.
/// </summary>
/// <param name="RootPath">Absolute path to the mounted volume root.</param>
/// <param name="VolumeLabel">Volume label, or the directory name when the label is unavailable.</param>
/// <param name="Model">Model string from <c>INFO_UF2.TXT</c>, when present.</param>
/// <param name="BoardId">Board-ID string from <c>INFO_UF2.TXT</c>, when present.</param>
/// <param name="Board">Chip family inferred from the bootloader info file.</param>
public sealed record DongleBootloaderVolume(
    string RootPath,
    string VolumeLabel,
    string? Model,
    string? BoardId,
    DongleBootloaderBoard Board);

/// <summary>
/// Reason a DS5Dongle firmware operation could not proceed.
/// </summary>
public enum DongleFirmwareError
{
    /// <summary>
    /// No error.
    /// </summary>
    None = 0,

    /// <summary>
    /// The selected firmware file does not exist.
    /// </summary>
    FileNotFound = 1,

    /// <summary>
    /// The selected file does not have a `.uf2` extension.
    /// </summary>
    NotUf2File = 2,

    /// <summary>
    /// The selected file is not a valid UF2 container.
    /// </summary>
    InvalidUf2File = 3,

    /// <summary>
    /// The UF2 family is not supported by the RP2 bootloader.
    /// </summary>
    UnsupportedFamily = 4,

    /// <summary>
    /// The UF2 targets a different chip family than the detected board.
    /// </summary>
    BoardMismatch = 5,

    /// <summary>
    /// The bootloader volume is no longer mounted.
    /// </summary>
    DestinationUnavailable = 6,

    /// <summary>
    /// The firmware file could not be written to the volume.
    /// </summary>
    CopyFailed = 7
}

/// <summary>
/// Result of validating a DS5Dongle firmware file.
/// </summary>
/// <param name="IsValid">Whether the file can be installed.</param>
/// <param name="Error">The reason validation failed, or <see cref="DongleFirmwareError.None"/>.</param>
public sealed record DongleFirmwareValidationResult(bool IsValid, DongleFirmwareError Error);

/// <summary>
/// Result of installing a DS5Dongle firmware file.
/// </summary>
/// <param name="Success">Whether the firmware was written successfully.</param>
/// <param name="Error">The reason installation failed, or <see cref="DongleFirmwareError.None"/>.</param>
public sealed record DongleFirmwareInstallResult(bool Success, DongleFirmwareError Error);

/// <summary>
/// Locates mounted RP2 UF2 bootloader volumes for DS5Dongle firmware updates.
/// </summary>
/// <remarks>
/// The RP2 bootloader presents itself as a FAT mass-storage volume containing
/// <c>INFO_UF2.TXT</c>. The volume label differs by chip family (<c>RP2350</c> on
/// RP2350 boards, <c>RPI-RP2</c> on RP2040 boards) and can be white-labelled, so the
/// info file is the marker rather than the label.
/// </remarks>
public sealed class DongleFirmwareService
{
    /// <summary>
    /// Size of one UF2 block.
    /// </summary>
    private const int Uf2BlockSize = 512;

    /// <summary>
    /// First UF2 block magic word.
    /// </summary>
    private const uint Uf2MagicStart0 = 0x0A324655;

    /// <summary>
    /// Second UF2 block magic word.
    /// </summary>
    private const uint Uf2MagicStart1 = 0x9E5D5157;

    /// <summary>
    /// Final UF2 block magic word.
    /// </summary>
    private const uint Uf2MagicEnd = 0x0AB16F30;

    /// <summary>
    /// UF2 flag marking a file-container block, which carries metadata rather than code.
    /// </summary>
    private const uint Uf2FlagFileContainer = 0x00001000;

    /// <summary>
    /// UF2 flag marking a block that carries a family ID.
    /// </summary>
    private const uint Uf2FlagFamilyIdPresent = 0x00002000;

    /// <summary>
    /// Maximum payload bytes in a UF2 block before the magic trailer.
    /// </summary>
    private const uint Uf2MaxPayloadSize = 476;

    /// <summary>
    /// Start of the RP2 external flash address window.
    /// </summary>
    private const uint Rp2FlashStart = 0x10000000;

    /// <summary>
    /// End (exclusive) of the RP2 external flash address window.
    /// </summary>
    private const uint Rp2FlashEnd = 0x12000000;

    /// <summary>
    /// RP2040 executable family ID.
    /// </summary>
    private const uint Rp2040FamilyId = 0xE48BFF56;

    /// <summary>
    /// Family ID for content written directly to flash, ignoring partitions.
    /// </summary>
    private const uint AbsoluteFamilyId = 0xE48BFF57;

    /// <summary>
    /// RP2350 Arm Secure executable family ID.
    /// </summary>
    private const uint Rp2350ArmSFirmwareFamilyId = 0xE48BFF59;

    /// <summary>
    /// RP2350 RISC-V executable family ID.
    /// </summary>
    private const uint Rp2350RiscVFirmwareFamilyId = 0xE48BFF5A;

    /// <summary>
    /// RP2350 Arm Non-Secure executable family ID.
    /// </summary>
    private const uint Rp2350ArmNsFirmwareFamilyId = 0xE48BFF5B;

    /// <summary>
    /// Logger instance.
    /// </summary>
    private static readonly DualSenseClientLogger _log = DualSenseClientLogger.For("DongleFirmwareService");

    /// <summary>
    /// Finds all mounted RP2 UF2 bootloader volumes.
    /// </summary>
    /// <returns>The mounted bootloader volumes; empty when none are available.</returns>
    public IReadOnlyList<DongleBootloaderVolume> FindBootloaderVolumes() => FindBootloaderVolumes(EnumerateCandidateRoots());

    /// <summary>
    /// Finds bootloader volumes among a set of candidate roots.
    /// </summary>
    /// <param name="candidateRoots">Directories to inspect.</param>
    /// <returns>The matching bootloader volumes, without duplicates.</returns>
    internal IReadOnlyList<DongleBootloaderVolume> FindBootloaderVolumes(IEnumerable<string> candidateRoots)
    {
        ArgumentNullException.ThrowIfNull(candidateRoots);

        List<DongleBootloaderVolume> volumes = [];
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string candidate in candidateRoots)
        {
            DongleBootloaderVolume? volume = TryReadBootloaderVolume(candidate);
            if (volume is null || !seen.Add(volume.RootPath))
            {
                continue;
            }

            volumes.Add(volume);
        }

        if (volumes.Count > 0)
        {
            _log.Debug($"Found {volumes.Count} RP2 bootloader volume(s)");
        }

        return volumes;
    }

    /// <summary>
    /// Validates that a file is a UF2 firmware image compatible with the detected board.
    /// </summary>
    /// <param name="uf2Path">Path to the selected `.uf2` file.</param>
    /// <param name="volume">Detected bootloader volume, or <c>null</c> when the board is unknown.</param>
    /// <returns>Whether the file is installable and, when not, the reason.</returns>
    public DongleFirmwareValidationResult ValidateUf2(string uf2Path, DongleBootloaderVolume? volume)
    {
        if (string.IsNullOrWhiteSpace(uf2Path) || !File.Exists(uf2Path))
        {
            return new DongleFirmwareValidationResult(false, DongleFirmwareError.FileNotFound);
        }

        if (!string.Equals(Path.GetExtension(uf2Path), ".uf2", StringComparison.OrdinalIgnoreCase))
        {
            return new DongleFirmwareValidationResult(false, DongleFirmwareError.NotUf2File);
        }

        try
        {
            using FileStream stream = new FileStream(uf2Path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length < Uf2BlockSize || stream.Length % Uf2BlockSize != 0)
            {
                _log.Warning($"Rejected UF2 '{uf2Path}': invalid length {stream.Length}");
                return new DongleFirmwareValidationResult(false, DongleFirmwareError.InvalidUf2File);
            }

            Uf2ScanResult scan = ScanUf2(stream);
            if (scan.Error != DongleFirmwareError.None)
            {
                _log.Warning($"Rejected UF2 '{uf2Path}': {scan.Error}");
                return new DongleFirmwareValidationResult(false, scan.Error);
            }

            if (scan.Family is null)
            {
                return new DongleFirmwareValidationResult(true, DongleFirmwareError.None);
            }

            if (!IsFamilyCompatible(scan.Family.Value, volume?.Board ?? DongleBootloaderBoard.Unknown))
            {
                _log.Warning(
                    $"Rejected UF2 '{uf2Path}': family 0x{scan.Family.Value:X8} does not match {volume?.Board}");
                return new DongleFirmwareValidationResult(false, DongleFirmwareError.BoardMismatch);
            }

            return new DongleFirmwareValidationResult(true, DongleFirmwareError.None);
        }
        catch (Exception ex) when (ex is IOException
                                       or InvalidDataException
                                       or UnauthorizedAccessException
                                       or ArgumentException
                                       or NotSupportedException)
        {
            _log.Warning($"Rejected UF2 '{uf2Path}': could not read the file", ex);
            return new DongleFirmwareValidationResult(false, DongleFirmwareError.InvalidUf2File);
        }
    }

    /// <summary>
    /// Copies a validated firmware file to the bootloader volume root.
    /// </summary>
    /// <param name="uf2Path">Path to the selected `.uf2` file.</param>
    /// <param name="volume">Detected bootloader volume.</param>
    /// <param name="progress">Optional progress sink receiving values from 0 to 1.</param>
    /// <param name="cancellationToken">Cancels the copy.</param>
    /// <returns>Whether the firmware was written and, when not, the reason.</returns>
    public async Task<DongleFirmwareInstallResult> InstallAsync(
        string uf2Path,
        DongleBootloaderVolume volume,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(volume);

        DongleFirmwareValidationResult validation = ValidateUf2(uf2Path, volume);
        if (!validation.IsValid)
        {
            return new DongleFirmwareInstallResult(false, validation.Error);
        }

        if (!Directory.Exists(volume.RootPath)
            || !File.Exists(Path.Combine(volume.RootPath, "INFO_UF2.TXT")))
        {
            return new DongleFirmwareInstallResult(false, DongleFirmwareError.DestinationUnavailable);
        }

        string destination = Path.Combine(volume.RootPath, Path.GetFileName(uf2Path));
        long total = 0;
        long written = 0;
        FileStream? source = null;
        FileStream? target = null;
        try
        {
            total = new FileInfo(uf2Path).Length;
            source = new FileStream(
                uf2Path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                128 * 1024,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            target = new FileStream(
                destination,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                128 * 1024,
                FileOptions.Asynchronous | FileOptions.SequentialScan);

            byte[] buffer = ArrayPool<byte>.Shared.Rent(128 * 1024);
            try
            {
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    int read = await source.ReadAsync(buffer.AsMemory(), cancellationToken);
                    if (read == 0)
                    {
                        break;
                    }

                    await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    written += read;
                    progress?.Report(total == 0 ? 1.0 : (double)written / total);
                }

                if (written != total)
                {
                    _log.Warning(
                        $"Firmware copy to '{volume.RootPath}' ended after {written} of {total} bytes");
                    return new DongleFirmwareInstallResult(false, DongleFirmwareError.CopyFailed);
                }

                await target.FlushAsync(cancellationToken);
                target.Flush(true);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }

            return new DongleFirmwareInstallResult(true, DongleFirmwareError.None);
        }
        catch (Exception ex) when (ex is IOException
                                       or UnauthorizedAccessException
                                       or NotSupportedException
                                       or OperationCanceledException)
        {
            bool volumeGone = IsVolumeGone(volume);
            if (ex is IOException && IsCopySuccessfulAfterFailure(total, written, volumeGone))
            {
                _log.Info(
                    $"Firmware copy to '{volume.RootPath}' ended after all bytes were written and the volume disappeared; the bootloader rebooted");
                return new DongleFirmwareInstallResult(true, DongleFirmwareError.None);
            }

            _log.Error($"Failed to install firmware '{uf2Path}' to '{volume.RootPath}'", ex);
            return new DongleFirmwareInstallResult(false, DongleFirmwareError.CopyFailed);
        }
        finally
        {
            if (source is not null)
            {
                await source.DisposeAsync();
            }

            if (target is not null)
            {
                try
                {
                    await target.DisposeAsync();
                }
                catch (IOException ex) when (total > 0 && written >= total && IsVolumeGone(volume))
                {
                    _log.Info($"Bootloader volume disappeared while closing the firmware file: {ex.Message}");
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
                {
                    _log.Debug($"Could not close the firmware destination for '{volume.RootPath}'", ex);
                }
            }
        }
    }

    /// <summary>
    /// Reads a directory as an RP2 bootloader volume when it contains <c>INFO_UF2.TXT</c>.
    /// </summary>
    /// <param name="rootPath">Directory to inspect.</param>
    /// <returns>The volume, or <c>null</c> when the directory is not a readable bootloader volume.</returns>
    internal static DongleBootloaderVolume? TryReadBootloaderVolume(string rootPath)
    {
        if (string.IsNullOrWhiteSpace(rootPath))
        {
            return null;
        }

        try
        {
            string fullRoot = Path.GetFullPath(rootPath);
            string infoPath = Path.Combine(fullRoot, "INFO_UF2.TXT");
            if (!File.Exists(infoPath))
            {
                return null;
            }

            string? model = null;
            string? boardId = null;
            foreach (string line in File.ReadAllLines(infoPath))
            {
                int colon = line.IndexOf(':');
                if (colon <= 0)
                {
                    continue;
                }

                string key = line[..colon].Trim();
                string value = line[(colon + 1)..].Trim();
                if (key.Equals("Model", StringComparison.OrdinalIgnoreCase))
                {
                    model = value;
                }
                else if (key.Equals("Board-ID", StringComparison.OrdinalIgnoreCase)
                         || key.Equals("Board ID", StringComparison.OrdinalIgnoreCase))
                {
                    boardId = value;
                }
            }

            DongleBootloaderBoard board = DetectBoard(model, boardId);
            return new DongleBootloaderVolume(fullRoot, GetVolumeLabel(fullRoot), model, boardId, board);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            _log.Debug($"Could not read bootloader information from '{rootPath}'", ex);
            return null;
        }
    }

    /// <summary>
    /// Scans every UF2 block, validates the block chain, and returns the image family.
    /// </summary>
    /// <param name="stream">UF2 file stream positioned anywhere.</param>
    /// <returns>The image family and validation outcome.</returns>
    private static Uf2ScanResult ScanUf2(FileStream stream)
    {
        byte[] block = new byte[Uf2BlockSize];
        long offset = 0;
        uint? family = null;
        bool hasCodeBlock = false;
        bool sequenceStarted = false;
        uint expectedBlocks = 0;
        uint nextBlockNo = 0;
        while (offset < stream.Length)
        {
            stream.Position = offset;
            stream.ReadExactly(block);
            if (!HasUf2Magic(block))
            {
                return new Uf2ScanResult(null, false, DongleFirmwareError.InvalidUf2File);
            }

            uint flags = BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(8));
            uint target = BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(12));
            uint payloadSize = BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(16));
            uint blockNo = BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(20));
            uint numBlocks = BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(24));
            if (payloadSize > Uf2MaxPayloadSize || numBlocks == 0 || blockNo >= numBlocks)
            {
                return new Uf2ScanResult(null, false, DongleFirmwareError.InvalidUf2File);
            }

            uint blockFamily = BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(28));
            bool familyPresent = (flags & Uf2FlagFamilyIdPresent) != 0;
            if ((flags & Uf2FlagFileContainer) != 0
                || (familyPresent && IsPicotoolAbsoluteBlock(block, flags, blockFamily)))
            {
                offset += Uf2BlockSize;
                continue;
            }

            if (!sequenceStarted)
            {
                if (blockNo != 0)
                {
                    return new Uf2ScanResult(null, false, DongleFirmwareError.InvalidUf2File);
                }

                sequenceStarted = true;
                expectedBlocks = numBlocks;
                nextBlockNo = 0;
            }
            else if (numBlocks != expectedBlocks || blockNo != nextBlockNo)
            {
                return new Uf2ScanResult(null, false, DongleFirmwareError.InvalidUf2File);
            }

            nextBlockNo++;
            if (payloadSize > 0 && target >= Rp2FlashStart && target < Rp2FlashEnd)
            {
                hasCodeBlock = true;
            }

            if (familyPresent)
            {
                if (!IsSupportedFamily(blockFamily))
                {
                    return new Uf2ScanResult(null, false, DongleFirmwareError.UnsupportedFamily);
                }

                if (family is not null && family.Value != blockFamily)
                {
                    return new Uf2ScanResult(null, false, DongleFirmwareError.UnsupportedFamily);
                }

                family = blockFamily;
            }

            offset += Uf2BlockSize;
        }

        if (!sequenceStarted || !hasCodeBlock || nextBlockNo != expectedBlocks)
        {
            return new Uf2ScanResult(null, false, DongleFirmwareError.InvalidUf2File);
        }

        return new Uf2ScanResult(family, true, DongleFirmwareError.None);
    }

    /// <summary>
    /// Returns whether a copy failure should be treated as a successful flash because the
    /// bootloader disappeared after receiving every byte.
    /// </summary>
    /// <param name="totalBytes">Expected firmware length.</param>
    /// <param name="writtenBytes">Bytes accepted by the destination stream.</param>
    /// <param name="volumeGone">Whether the bootloader volume is no longer mounted.</param>
    internal static bool IsCopySuccessfulAfterFailure(long totalBytes, long writtenBytes, bool volumeGone) =>
        volumeGone && totalBytes > 0 && writtenBytes >= totalBytes;

    /// <summary>
    /// Returns whether the bootloader volume is no longer mounted.
    /// </summary>
    /// <param name="volume">Volume to inspect.</param>
    private static bool IsVolumeGone(DongleBootloaderVolume volume)
    {
        return !Directory.Exists(volume.RootPath)
               || !File.Exists(Path.Combine(volume.RootPath, "INFO_UF2.TXT"));
    }

    /// <summary>
    /// Returns whether a block starts and ends with the UF2 magic words.
    /// </summary>
    /// <param name="block">Block bytes.</param>
    private static bool HasUf2Magic(ReadOnlySpan<byte> block)
    {
        return block.Length >= Uf2BlockSize
               && BinaryPrimitives.ReadUInt32LittleEndian(block[..4]) == Uf2MagicStart0
               && BinaryPrimitives.ReadUInt32LittleEndian(block.Slice(4, 4)) == Uf2MagicStart1
               && BinaryPrimitives.ReadUInt32LittleEndian(block.Slice(508, 4)) == Uf2MagicEnd;
    }

    /// <summary>
    /// Returns whether a block is the small absolute-family header that <c>picotool</c>
    /// prepends to RP2350 images. It must not mask the real image family that follows.
    /// </summary>
    /// <param name="block">Block bytes.</param>
    /// <param name="flags">Block flags.</param>
    /// <param name="family">Family ID carried by the block.</param>
    private static bool IsPicotoolAbsoluteBlock(ReadOnlySpan<byte> block, uint flags, uint family)
    {
        return family == AbsoluteFamilyId
               && (flags & Uf2FlagFamilyIdPresent) != 0
               && BinaryPrimitives.ReadUInt32LittleEndian(block.Slice(16, 4)) == 256
               && BinaryPrimitives.ReadUInt32LittleEndian(block.Slice(20, 4)) == 0
               && BinaryPrimitives.ReadUInt32LittleEndian(block.Slice(24, 4)) == 2
               && block[32] == 0xEF
               && block[32 + 255] == 0xEF;
    }

    /// <summary>
    /// Returns whether the RP2 bootloader recognizes a UF2 family ID.
    /// </summary>
    /// <param name="family">UF2 family ID.</param>
    private static bool IsSupportedFamily(uint family)
    {
        return family is Rp2040FamilyId
            or AbsoluteFamilyId
            or Rp2350ArmSFirmwareFamilyId
            or Rp2350RiscVFirmwareFamilyId
            or Rp2350ArmNsFirmwareFamilyId;
    }

    /// <summary>
    /// Returns whether a UF2 family can run on the detected board.
    /// </summary>
    /// <param name="family">UF2 family ID.</param>
    /// <param name="board">Detected board family.</param>
    private static bool IsFamilyCompatible(uint family, DongleBootloaderBoard board)
    {
        if (family == AbsoluteFamilyId)
        {
            return true;
        }

        return board switch
        {
            DongleBootloaderBoard.Rp2040 => family == Rp2040FamilyId,
            DongleBootloaderBoard.Rp2350 => family is Rp2350ArmSFirmwareFamilyId
                or Rp2350RiscVFirmwareFamilyId
                or Rp2350ArmNsFirmwareFamilyId,
            _ => true
        };
    }

    /// <summary>
    /// Returns whether a drive type should be probed for a bootloader volume. Network and
    /// optical drives are skipped on Windows because probing them can block indefinitely.
    /// </summary>
    /// <param name="driveType">Drive type reported by <see cref="DriveInfo"/>.</param>
    /// <param name="isWindows">Whether the current platform is Windows.</param>
    internal static bool ShouldProbeDrive(DriveType driveType, bool isWindows)
    {
        return !isWindows
               || driveType is not (DriveType.Network or DriveType.CDRom or DriveType.NoRootDirectory);
    }

    /// <summary>
    /// Enumerates mounted drive roots reported by <see cref="DriveInfo.GetDrives"/>.
    /// </summary>
    private static IEnumerable<string> EnumerateCandidateRoots()
    {
        DriveInfo[] drives;
        try
        {
            drives = DriveInfo.GetDrives();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Debug("Could not enumerate drives", ex);
            drives = [];
        }

        bool isWindows = OperatingSystem.IsWindows();
        foreach (DriveInfo drive in drives)
        {
            string? root = null;
            try
            {
                if (drive.IsReady && ShouldProbeDrive(drive.DriveType, isWindows))
                {
                    root = drive.RootDirectory.FullName;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                _log.Debug($"Could not inspect drive '{drive.Name}'", ex);
            }

            if (root is not null)
            {
                yield return root;
            }
        }
    }

    /// <summary>
    /// Returns the volume label for a root, falling back to its directory name.
    /// </summary>
    /// <param name="rootPath">Absolute volume root path.</param>
    private static string GetVolumeLabel(string rootPath)
    {
        try
        {
            string label = new DriveInfo(rootPath).VolumeLabel;
            if (!string.IsNullOrWhiteSpace(label))
            {
                return label;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            _log.Debug($"Could not read the volume label for '{rootPath}'", ex);
        }

        string trimmed = rootPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string name = Path.GetFileName(trimmed);
        return string.IsNullOrEmpty(name) ? rootPath : name;
    }

    /// <summary>
    /// Result of scanning a UF2 file's block chain.
    /// </summary>
    /// <param name="Family">Image family ID, or <c>null</c> for legacy files.</param>
    /// <param name="HasCodeBlock">Whether at least one flash-targeted payload block was found.</param>
    /// <param name="Error">Validation error, or <see cref="DongleFirmwareError.None"/>.</param>
    private readonly record struct Uf2ScanResult(
        uint? Family,
        bool HasCodeBlock,
        DongleFirmwareError Error);

    /// <summary>
    /// Infers the RP2 chip family from the bootloader info strings.
    /// </summary>
    /// <param name="model">Model string, if present.</param>
    /// <param name="boardId">Board-ID string, if present.</param>
    private static DongleBootloaderBoard DetectBoard(string? model, string? boardId)
    {
        string combined = $"{model} {boardId}";
        if (combined.Contains("2350", StringComparison.OrdinalIgnoreCase))
        {
            return DongleBootloaderBoard.Rp2350;
        }

        if (combined.Contains("2040", StringComparison.OrdinalIgnoreCase)
            || combined.Contains("RPI-RP2", StringComparison.OrdinalIgnoreCase))
        {
            return DongleBootloaderBoard.Rp2040;
        }

        return DongleBootloaderBoard.Unknown;
    }
}