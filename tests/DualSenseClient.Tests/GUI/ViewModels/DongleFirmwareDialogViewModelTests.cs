using DualSenseClient.Controllers.DualSense.Dongle;
using DualSenseClient.GUI.ViewModels.Dialogs;

namespace DualSenseClient.Tests.GUI.ViewModels;

[TestFixture]
public class DongleFirmwareDialogViewModelTests
{
    [Test]
    public void SelectVolume_NoVolumes_ReturnsNull() => Assert.That(DongleFirmwareDialogViewModel.SelectVolume([]), Is.Null);

    [Test]
    public void SelectVolume_OneVolume_ReturnsIt()
    {
        DongleBootloaderVolume volume = Volume("D:\\");

        Assert.That(DongleFirmwareDialogViewModel.SelectVolume([volume]), Is.SameAs(volume));
    }

    [Test]
    public void SelectVolume_MultipleVolumes_DoesNotAutoSelect()
    {
        Assert.That(
            DongleFirmwareDialogViewModel.SelectVolume([Volume("D:\\"), Volume("E:\\")]),
            Is.Null);
    }

    [Test]
    public void BuildDisplayName_Rp2350LabelMatchesBoard_DoesNotRepeatLabel()
    {
        DongleBootloaderVolume volume = Volume("D:\\");

        Assert.That(
            DongleFirmwareDialogViewModel.BuildDisplayName(volume),
            Is.EqualTo("RP2350 at D:\\"));
    }

    [Test]
    public void BuildDisplayName_Rp2040LabelDiffers_IncludesLabel()
    {
        DongleBootloaderVolume volume = new DongleBootloaderVolume(
            "E:\\",
            "RPI-RP2",
            null,
            null,
            DongleBootloaderBoard.Rp2040);

        Assert.That(
            DongleFirmwareDialogViewModel.BuildDisplayName(volume),
            Is.EqualTo("RP2040 (RPI-RP2) at E:\\"));
    }

    private static DongleBootloaderVolume Volume(string root) =>
        new DongleBootloaderVolume(
            root,
            "RP2350",
            null,
            null,
            DongleBootloaderBoard.Rp2350);
}