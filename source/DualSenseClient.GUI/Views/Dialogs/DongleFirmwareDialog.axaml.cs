using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Microsoft.Extensions.DependencyInjection;
using DualSenseClient.Controllers.DualSense.Dongle;
using DualSenseClient.GUI.Services;
using DualSenseClient.GUI.ViewModels.Dialogs;

namespace DualSenseClient.GUI.Views.Dialogs;

/// <summary>
/// Content for the DS5Dongle firmware update dialog.
/// </summary>
public partial class DongleFirmwareDialog : UserControl
{
    /// <summary>
    /// Initializes the dialog content and its ViewModel.
    /// </summary>
    public DongleFirmwareDialog()
    {
        InitializeComponent();
        ViewModel = new DongleFirmwareDialogViewModel(
            App.Services.GetRequiredService<DongleFirmwareService>());
        DataContext = ViewModel;
    }

    /// <summary>
    /// ViewModel driving the dialog.
    /// </summary>
    public DongleFirmwareDialogViewModel ViewModel { get; }

    /// <summary>
    /// Starts a bootloader check when the dialog is displayed.
    /// </summary>
    /// <param name="e">The routed event arguments.</param>
    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        ViewModel.RefreshCommand.Execute(null);
    }

    /// <summary>
    /// Opens the firmware file picker and installs the selected file.
    /// </summary>
    private async void OnInstallClick(object? sender, RoutedEventArgs e)
    {
        TopLevel? top = TopLevel.GetTopLevel(this);
        if (top?.StorageProvider is not { } provider)
        {
            return;
        }

        IReadOnlyList<IStorageFile> files = await provider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = LocalizationService.GetText("DongleFirmwareDialog.PickTitle"),
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType(LocalizationService.GetText("DongleFirmwareDialog.FileType"))
                {
                    Patterns = ["*.uf2"]
                }
            ]
        });

        if (files.Count > 0)
        {
            await ViewModel.InstallAsync(files[0].Path.LocalPath);
        }
    }
}