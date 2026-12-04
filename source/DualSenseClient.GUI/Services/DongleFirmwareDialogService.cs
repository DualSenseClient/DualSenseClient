using System.Threading.Tasks;
using FluentAvalonia.UI.Controls;
using DualSenseClient.GUI.ViewModels.Dialogs;
using DualSenseClient.GUI.Views.Dialogs;

namespace DualSenseClient.GUI.Services;

/// <summary>
/// Shows the DS5Dongle firmware update dialog.
/// </summary>
public interface IDongleFirmwareDialogService
{
    /// <summary>
    /// Opens the firmware update dialog and waits until it closes.
    /// </summary>
    Task ShowAsync();
}

/// <summary>
/// Default implementation of <see cref="IDongleFirmwareDialogService"/>.
/// </summary>
public sealed class DongleFirmwareDialogService : IDongleFirmwareDialogService
{
    /// <inheritdoc />
    public async Task ShowAsync()
    {
        DongleFirmwareDialog content = new DongleFirmwareDialog();
        FAContentDialog dialog = new FAContentDialog
        {
            Title = LocalizationService.GetText("DongleFirmwareDialog.Title"),
            Content = content,
            CloseButtonText = LocalizationService.GetText("DongleFirmwareDialog.Close"),
            DefaultButton = FAContentDialogButton.Close
        };

        dialog.Closing += (_, e) =>
        {
            if (content.ViewModel.IsInstalling)
            {
                e.Cancel = true;
            }
        };

        void UpdateCloseButtonState()
        {
            dialog.Classes.Set("firmware-installing", content.ViewModel.IsInstalling);
        }

        content.ViewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(DongleFirmwareDialogViewModel.IsInstalling))
            {
                UpdateCloseButtonState();
            }
        };
        UpdateCloseButtonState();

        await dialog.ShowAsync();
    }
}