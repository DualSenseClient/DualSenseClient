using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DualSenseClient.Controllers.DualSense.Dongle;
using DualSenseClient.GUI.Services;
using DualSenseClient.Logging;

namespace DualSenseClient.GUI.ViewModels.Dialogs;

/// <summary>
/// Drives the DS5Dongle firmware update dialog: bootloader detection, progress, and results.
/// </summary>
public partial class DongleFirmwareDialogViewModel : ObservableObject
{
    /// <summary>
    /// Firmware service that locates the bootloader volume and writes the image.
    /// </summary>
    private readonly DongleFirmwareService _firmwareService;

    /// <summary>
    /// Logger instance.
    /// </summary>
    private static readonly DualSenseClientLogger _log = DualSenseClientLogger.For("DongleFirmwareDialog");

    /// <summary>
    /// Bootloader volumes available for the user to choose from.
    /// </summary>
    public ObservableCollection<DongleVolumeChoice> Volumes { get; } = [];

    /// <summary>
    /// Volume selected in the picker, or <c>null</c> when the choice is ambiguous.
    /// </summary>
    [ObservableProperty] private DongleVolumeChoice? selectedVolume;

    /// <summary>
    /// Whether more than one bootloader volume is detected and the picker is visible.
    /// </summary>
    [ObservableProperty] private bool hasMultipleVolumes;

    /// <summary>
    /// Initializes a new instance of <see cref="DongleFirmwareDialogViewModel"/>.
    /// </summary>
    /// <param name="firmwareService">Firmware service to use for detection and installation.</param>
    public DongleFirmwareDialogViewModel(DongleFirmwareService firmwareService)
    {
        _firmwareService = firmwareService;
    }

    /// <summary>
    /// Whether a detection or install operation is running.
    /// </summary>
    [ObservableProperty] private bool isBusy;

    /// <summary>
    /// Whether firmware is currently being written. Dialog closing is blocked only while
    /// this is true; a scan may be abandoned.
    /// </summary>
    [ObservableProperty] private bool isInstalling;

    /// <summary>
    /// Headline shown in the dialog.
    /// </summary>
    [ObservableProperty] private string statusTitle = string.Empty;

    /// <summary>
    /// Supporting text shown under the headline.
    /// </summary>
    [ObservableProperty] private string statusDetail = string.Empty;

    /// <summary>
    /// Whether the install button is enabled.
    /// </summary>
    [ObservableProperty] private bool canInstall;

    /// <summary>
    /// Whether the progress bar is visible.
    /// </summary>
    [ObservableProperty] private bool showProgress;

    /// <summary>
    /// Whether the progress bar is in its indeterminate state.
    /// </summary>
    [ObservableProperty] private bool isProgressIndeterminate;

    /// <summary>
    /// Copy progress from 0 to 100.
    /// </summary>
    [ObservableProperty] private double progress;

    /// <summary>
    /// Re-scans mounted volumes for the dongle bootloader.
    /// </summary>
    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        CanInstall = false;
        ShowProgress = false;
        HasMultipleVolumes = false;
        SelectedVolume = null;
        Volumes.Clear();
        StatusTitle = LocalizationService.GetText("DongleFirmwareDialog.Status.Checking");
        StatusDetail = string.Empty;
        try
        {
            IReadOnlyList<DongleBootloaderVolume> volumes =
                await Task.Run(_firmwareService.FindBootloaderVolumes);
            foreach (DongleBootloaderVolume volume in volumes)
            {
                Volumes.Add(new DongleVolumeChoice(volume, BuildDisplayName(volume)));
            }

            DongleBootloaderVolume? autoSelected = SelectVolume(volumes);
            SelectedVolume = autoSelected is null
                ? null
                : Volumes.First(choice => choice.Volume == autoSelected);
            HasMultipleVolumes = volumes.Count > 1;
            if (autoSelected is not null)
            {
                StatusTitle = LocalizationService.GetText("DongleFirmwareDialog.Status.Detected");
                StatusDetail = string.Format(
                    LocalizationService.GetText("DongleFirmwareDialog.Status.DetectedDetail"),
                    GetBoardText(autoSelected.Board),
                    autoSelected.RootPath);
                CanInstall = true;
                _log.Debug($"Detected dongle bootloader at '{autoSelected.RootPath}'");
            }
            else if (volumes.Count > 1)
            {
                StatusTitle = LocalizationService.GetText("DongleFirmwareDialog.Status.MultipleDetected");
                StatusDetail = LocalizationService.GetText("DongleFirmwareDialog.Status.MultipleDetectedDetail");
                CanInstall = false;
                _log.Debug($"Detected {volumes.Count} RP2 bootloader volumes; waiting for user selection");
            }
            else
            {
                StatusTitle = LocalizationService.GetText("DongleFirmwareDialog.Status.NotDetected");
                StatusDetail = LocalizationService.GetText("DongleFirmwareDialog.Status.NotDetectedDetail");
                _log.Debug("No dongle bootloader volume detected");
            }
        }
        catch (Exception ex)
        {
            SelectedVolume = null;
            Volumes.Clear();
            HasMultipleVolumes = false;
            StatusTitle = LocalizationService.GetText("DongleFirmwareDialog.Status.NotDetected");
            StatusDetail = LocalizationService.GetText("DongleFirmwareDialog.Status.NotDetectedDetail");
            _log.Error("Failed to scan for the dongle bootloader", ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Installs the selected firmware file to the detected bootloader volume.
    /// </summary>
    /// <param name="uf2Path">Path to the selected `.uf2` file.</param>
    public async Task InstallAsync(string uf2Path)
    {
        DongleVolumeChoice? choice = SelectedVolume;
        if (IsBusy || choice is null)
        {
            return;
        }

        IsBusy = true;
        IsInstalling = true;
        CanInstall = false;
        ShowProgress = true;
        IsProgressIndeterminate = false;
        Progress = 0;
        StatusTitle = string.Format(
            LocalizationService.GetText("DongleFirmwareDialog.Status.Installing"),
            Path.GetFileName(uf2Path));
        StatusDetail = string.Empty;
        try
        {
            Progress<double> progress = new Progress<double>(value => Progress = value * 100.0);
            DongleFirmwareInstallResult result =
                await _firmwareService.InstallAsync(uf2Path, choice.Volume, progress);
            if (result.Success)
            {
                Progress = 100;
                StatusTitle = LocalizationService.GetText("DongleFirmwareDialog.Status.Installed");
                StatusDetail = LocalizationService.GetText("DongleFirmwareDialog.Status.InstalledDetail");
                _log.Info($"Installed dongle firmware '{uf2Path}'");
                HasMultipleVolumes = false;
                Volumes.Clear();
                SelectedVolume = null;
            }
            else
            {
                StatusTitle = LocalizationService.GetText("DongleFirmwareDialog.Status.Failed");
                StatusDetail = GetErrorText(result.Error);
                CanInstall = Directory.Exists(choice.Volume.RootPath)
                             && File.Exists(Path.Combine(choice.Volume.RootPath, "INFO_UF2.TXT"));
                _log.Warning($"Dongle firmware install failed: {result.Error}");
            }
        }
        catch (Exception ex)
        {
            StatusTitle = LocalizationService.GetText("DongleFirmwareDialog.Status.Failed");
            StatusDetail = LocalizationService.GetText("DongleFirmwareDialog.Error.CopyFailed");
            CanInstall = SelectedVolume is not null;
            _log.Error("Failed to install dongle firmware", ex);
        }
        finally
        {
            IsBusy = false;
            IsInstalling = false;
            ShowProgress = false;
        }
    }

    /// <summary>
    /// Enables installation when the user selects a volume and shows the selection.
    /// </summary>
    /// <param name="oldValue">Previously selected volume choice.</param>
    /// <param name="newValue">Newly selected volume choice, or <c>null</c>.</param>
    partial void OnSelectedVolumeChanged(DongleVolumeChoice? oldValue, DongleVolumeChoice? newValue)
    {
        CanInstall = newValue is not null && !IsInstalling;
        if (!HasMultipleVolumes)
        {
            return;
        }

        if (newValue is null)
        {
            StatusTitle = LocalizationService.GetText("DongleFirmwareDialog.Status.MultipleDetected");
            StatusDetail = LocalizationService.GetText("DongleFirmwareDialog.Status.MultipleDetectedDetail");
            return;
        }

        StatusTitle = LocalizationService.GetText("DongleFirmwareDialog.Status.Detected");
        StatusDetail = string.Format(
            LocalizationService.GetText("DongleFirmwareDialog.Status.SelectedDetail"),
            newValue.DisplayName);
    }

    /// <summary>
    /// Returns the only detected bootloader volume, or <c>null</c> when there are none or
    /// more than one so the user must resolve the ambiguity.
    /// </summary>
    /// <param name="volumes">Volumes found by the last scan.</param>
    internal static DongleBootloaderVolume? SelectVolume(IReadOnlyList<DongleBootloaderVolume> volumes) => volumes.Count == 1 ? volumes[0] : null;

    /// <summary>
    /// Builds the user-facing label for a bootloader volume.
    /// </summary>
    /// <param name="volume">Detected bootloader volume.</param>
    internal static string BuildDisplayName(DongleBootloaderVolume volume)
    {
        string board = GetBoardText(volume.Board);
        if (string.Equals(volume.VolumeLabel, board, StringComparison.OrdinalIgnoreCase))
        {
            return $"{board} at {volume.RootPath}";
        }

        return $"{board} ({volume.VolumeLabel}) at {volume.RootPath}";
    }

    /// <summary>
    /// Returns the display name for a bootloader board family.
    /// </summary>
    /// <param name="board">Detected board family.</param>
    private static string GetBoardText(DongleBootloaderBoard board)
    {
        return board switch
        {
            DongleBootloaderBoard.Rp2040 => "RP2040",
            DongleBootloaderBoard.Rp2350 => "RP2350",
            _ => LocalizationService.GetText("DongleFirmwareDialog.Board.Unknown")
        };
    }

    /// <summary>
    /// Maps a firmware error to its localized message.
    /// </summary>
    /// <param name="error">Firmware error code.</param>
    private static string GetErrorText(DongleFirmwareError error)
    {
        return error switch
        {
            DongleFirmwareError.None => string.Empty,
            DongleFirmwareError.FileNotFound =>
                LocalizationService.GetText("DongleFirmwareDialog.Error.FileNotFound"),
            DongleFirmwareError.NotUf2File =>
                LocalizationService.GetText("DongleFirmwareDialog.Error.NotUf2File"),
            DongleFirmwareError.InvalidUf2File =>
                LocalizationService.GetText("DongleFirmwareDialog.Error.InvalidUf2File"),
            DongleFirmwareError.UnsupportedFamily =>
                LocalizationService.GetText("DongleFirmwareDialog.Error.UnsupportedFamily"),
            DongleFirmwareError.BoardMismatch =>
                LocalizationService.GetText("DongleFirmwareDialog.Error.BoardMismatch"),
            DongleFirmwareError.DestinationUnavailable =>
                LocalizationService.GetText("DongleFirmwareDialog.Error.DestinationUnavailable"),
            _ => LocalizationService.GetText("DongleFirmwareDialog.Error.CopyFailed")
        };
    }
}