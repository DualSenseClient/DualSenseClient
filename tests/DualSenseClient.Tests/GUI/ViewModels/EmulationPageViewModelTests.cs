using System;
using System.Collections.Generic;
using System.IO;
using DualSenseClient.Controllers;
using DualSenseClient.Controllers.Devices;
using DualSenseClient.Controllers.Emulation;
using DualSenseClient.Controllers.Profiles;
using DualSenseClient.GUI.Models.Items;
using DualSenseClient.GUI.Services;
using DualSenseClient.GUI.ViewModels;
using DualSenseClient.GUI.ViewModels.Pages;
using DualSenseClient.Hid;
using DualSenseClient.Settings;
using DualSenseClient.Settings.Sections;

namespace DualSenseClient.Tests.GUI.ViewModels;

/// <summary>
/// Tests for the emulation page mode gating: turning emulation off must stay possible
/// when the Linux helper is unavailable, while enabling other modes stays rejected.
/// </summary>
// This fixture mutates the shared EmulationService.IsAvailableTestOverride static, so it must
// not run in parallel with the other fixture touching the same override.
[TestFixture]
[NonParallelizable]
public sealed class EmulationPageViewModelTests
{
    private string _tempDir = null!;
    private ControllerInfoService _controllerInfo = null!;
    private MainViewModel _mainViewModel = null!;
    private FakeEmulationService _emulation = null!;
    private DualSenseDevice _device = null!;

    [SetUp]
    public void Setup()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"EmulationPageViewModelTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _controllerInfo = new ControllerInfoService(controllersPath: Path.Combine(_tempDir, "Config", "controllers.json"));
        _emulation = new FakeEmulationService();
        _mainViewModel = new MainViewModel(new FakeScanner(), new FakeTracker(), new FakePopups(), new FakeActivation(), _controllerInfo,
            new SettingsService(settingsPath: Path.Combine(_tempDir, "Config", "config.json")));
        _device = new DualSenseDevice(new StubHidDevice(), new StubHidDeviceInfo($"test-{Guid.NewGuid():N}"));
    }

    [TearDown]
    public void TearDown()
    {
        EmulationService.IsAvailableTestOverride = null;
        _device.Dispose();
        _emulation.Dispose();
        _mainViewModel.Dispose();
        try
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, true);
            }
        }
        catch
        {
            // Cleanup is best-effort.
        }
    }

    [Test]
    public void IsModeSelectable_OffWithoutAvailability_ReturnsTrue()
    {
        Assert.That(EmulationPageViewModel.IsModeSelectable(EmulationMode.Off, true, false, false), Is.True,
            "Off must stay selectable so a stuck non-Off mode can be cleared without the helper");
    }

    [Test]
    public void IsModeSelectable_NonOffWithoutAvailability_ReturnsFalse()
    {
        Assert.That(EmulationPageViewModel.IsModeSelectable(EmulationMode.DualSense, true, false, false), Is.False,
            "enabling a mode must stay rejected while the helper is unavailable");
    }

    [Test]
    public void IsModeSelectable_OffWhileCreating_ReturnsFalse()
    {
        Assert.That(EmulationPageViewModel.IsModeSelectable(EmulationMode.Off, true, true, true), Is.False,
            "no mode change is allowed while the virtual controller is being created");
    }

    [Test]
    public void CanToggleEmulation_WithoutAvailabilityAndStoredMode_ReturnsTrue()
    {
        EmulationService.IsAvailableTestOverride = false;
        _controllerInfo.SaveEmulationSettings(ControllerKeyFactory.From(_device), new EmulationSettings
        {
            Mode = EmulationMode.Xbox360
        });
        _mainViewModel.SelectedItem = new ControllerItem(_device, "Test DualSense");
        EmulationPageViewModel viewModel = new EmulationPageViewModel(_mainViewModel, _controllerInfo, _emulation, null, ["Skin"]);

        Assert.That(viewModel.CanToggleEmulation, Is.True,
            "the toggle stays usable without the helper so the stored mode can be turned off");
    }

    [Test]
    public void CanToggleEmulation_WhileCreating_ReturnsFalse()
    {
        EmulationService.IsAvailableTestOverride = true;
        _controllerInfo.SaveEmulationSettings(ControllerKeyFactory.From(_device), new EmulationSettings
        {
            Mode = EmulationMode.Xbox360
        });
        _emulation.IsCreating = true;
        _mainViewModel.SelectedItem = new ControllerItem(_device, "Test DualSense");
        EmulationPageViewModel viewModel = new EmulationPageViewModel(_mainViewModel, _controllerInfo, _emulation, null, ["Skin"]);

        Assert.That(viewModel.CanToggleEmulation, Is.False,
            "the toggle is unusable while the virtual controller is being created");
    }

    [Test]
    public void DisableWithoutAvailability_ClearsStoredModeToOff()
    {
        EmulationService.IsAvailableTestOverride = false;
        _controllerInfo.SaveEmulationSettings(ControllerKeyFactory.From(_device), new EmulationSettings
        {
            Mode = EmulationMode.Xbox360
        });
        _mainViewModel.SelectedItem = new ControllerItem(_device, "Test DualSense");
        EmulationPageViewModel viewModel = new EmulationPageViewModel(_mainViewModel, _controllerInfo, _emulation, null, ["Skin"]);

        Assert.That(viewModel.IsEmulationEnabled, Is.True, "precondition: the stored non-Off mode is active");

        viewModel.IsEmulationEnabled = false;

        Assert.Multiple(() =>
        {
            Assert.That(viewModel.CanDisableEmulation, Is.True, "disabling stays offered without the helper");
            Assert.That(_controllerInfo.GetEmulationSettings(ControllerKeyFactory.From(_device)).Mode,
                Is.EqualTo(EmulationMode.Off), "disabling clears the stored mode to Off");
        });
    }

    /// <summary>Test-only <see cref="IControllerScanner"/> that never reports controllers.</summary>
    private sealed class FakeScanner : IControllerScanner
    {
        /// <inheritdoc/>
        public IReadOnlyList<IControllerDevice> Scan() => [];

        /// <inheritdoc/>
        public event EventHandler<ControllerConnectionEventArgs>? ControllerConnected
        {
            add { }
            remove { }
        }

        /// <inheritdoc/>
        public event EventHandler<ControllerConnectionEventArgs>? ControllerDisconnected
        {
            add { }
            remove { }
        }

        /// <inheritdoc/>
        public void StartWatching(int intervalMs = 1000)
        {
        }

        /// <inheritdoc/>
        public void StopWatching()
        {
        }

        /// <inheritdoc/>
        public void Dispose()
        {
        }
    }

    /// <summary>Test-only <see cref="IControllerTracker"/> that tracks nothing.</summary>
    private sealed class FakeTracker : IControllerTracker
    {
        /// <inheritdoc/>
        public IControllerDevice? ActiveController
        {
            get
            {
                return null;
            }
        }

        /// <inheritdoc/>
        public IReadOnlyCollection<IControllerDevice> Controllers
        {
            get
            {
                return [];
            }
        }

        /// <inheritdoc/>
        public void SelectController(IControllerDevice? controller)
        {
        }

        /// <inheritdoc/>
        public void TrackController(IControllerDevice controller)
        {
        }

        /// <inheritdoc/>
        public void UntrackController(IControllerDevice controller)
        {
        }

        /// <inheritdoc/>
        public event EventHandler? ActiveControllerChanged
        {
            add { }
            remove { }
        }

        /// <inheritdoc/>
        public event EventHandler? ControllersChanged
        {
            add { }
            remove { }
        }

        /// <inheritdoc/>
        public void Dispose()
        {
        }
    }

    /// <summary>Test-only <see cref="INotificationPopupService"/> that drops every popup.</summary>
    private sealed class FakePopups : INotificationPopupService
    {
        /// <inheritdoc/>
        public void ShowConnection(string displayName, string connectionType, bool connected)
        {
        }

        /// <inheritdoc/>
        public void ShowLowBattery(string displayName, int percentage)
        {
        }

        /// <inheritdoc/>
        public void ShowChargeComplete(string displayName, int percentage)
        {
        }

        /// <inheritdoc/>
        public void ShowMessage(string title, string message, TimeSpan? duration = null, string? url = null)
        {
        }

        /// <inheritdoc/>
        public Guid ShowStickyNotification(string title, string message) => Guid.Empty;

        /// <inheritdoc/>
        public void DismissStickyNotification(Guid id)
        {
        }
    }

    /// <summary>Test-only <see cref="IProfileActivation"/> that resolves no profile.</summary>
    private sealed class FakeActivation : IProfileActivation
    {
        /// <inheritdoc/>
        public Profile? GetActiveProfile(DualSenseDevice device) => null;

        /// <inheritdoc/>
        public void Activate(DualSenseDevice device)
        {
        }

        /// <inheritdoc/>
        public void Activate(DualSenseDevice device, Profile profile)
        {
        }

        /// <inheritdoc/>
        public void Bind(DualSenseDevice device, Profile profile)
        {
        }

        /// <inheritdoc/>
        public bool RenameProfile(string oldName, string newName) => false;

        /// <inheritdoc/>
        public bool DeleteProfile(string name) => false;

        /// <inheritdoc/>
        public event EventHandler<ActiveProfileChangedEventArgs>? ActiveProfileChanged
        {
            add { }
            remove { }
        }

        /// <inheritdoc/>
        public void Dispose()
        {
        }
    }

    /// <summary>Test-only <see cref="IEmulationService"/> reporting an idle Off entry.</summary>
    private sealed class FakeEmulationService : IEmulationService
    {
        /// <summary>Whether the reported status carries the creating flag.</summary>
        internal bool IsCreating { get; set; }

        /// <inheritdoc/>
        public EmulationStatus GetStatus(DualSenseDevice device) => new EmulationStatus(EmulationMode.Off, false, null, null, IsCreating);

        /// <inheritdoc/>
        public event EventHandler? StateChanged
        {
            add { }
            remove { }
        }

        /// <inheritdoc/>
        public void Start()
        {
        }

        /// <inheritdoc/>
        public void Refresh()
        {
        }

        /// <inheritdoc/>
        public void ApplyButtonMappings(DualSenseDevice device)
        {
        }

        /// <inheritdoc/>
        public void SetTemporaryOverride(DualSenseDevice device, EmulationOverride? overrides)
        {
        }

        /// <inheritdoc/>
        public void Dispose()
        {
        }
    }

    /// <summary>Stub HID device of the physical controller; reads always time out.</summary>
    private sealed class StubHidDevice : IHidDevice
    {
        /// <inheritdoc/>
        public ushort VendorId
        {
            get
            {
                return 0x054C;
            }
        }

        /// <inheritdoc/>
        public ushort ProductId
        {
            get
            {
                return 0x0CE6;
            }
        }

        /// <inheritdoc/>
        public string DevicePath
        {
            get
            {
                return "test";
            }
        }

        /// <inheritdoc/>
        public bool IsConnected
        {
            get
            {
                return true;
            }
        }

        /// <inheritdoc/>
        public int Read(byte[] buffer, int offset, int count, int timeoutMs) => 0;

        /// <inheritdoc/>
        public Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) => Task.FromResult(0);

        /// <inheritdoc/>
        public int Write(byte[] buffer, int offset, int count) => count;

        /// <inheritdoc/>
        public byte[] GetFeatureReport(byte reportId, int bufferSize = 64) => [];

        /// <inheritdoc/>
        public void SendFeatureReport(byte[] buffer, int offset, int count)
        {
        }

        /// <inheritdoc/>
        public string GetProductName() => "Test DualSense";

        /// <inheritdoc/>
        public void Dispose()
        {
        }
    }

    /// <summary>Stub HID device info; the path identifies the controller's stored settings.</summary>
    private sealed class StubHidDeviceInfo(string path) : IHidDeviceInfo
    {
        /// <inheritdoc/>
        public string Path
        {
            get
            {
                return path;
            }
        }

        /// <inheritdoc/>
        public ushort VendorId
        {
            get
            {
                return 0x054C;
            }
        }

        /// <inheritdoc/>
        public ushort ProductId
        {
            get
            {
                return 0x0CE6;
            }
        }

        /// <inheritdoc/>
        public string ProductName
        {
            get
            {
                return "Test DualSense";
            }
        }

        /// <inheritdoc/>
        public string Manufacturer
        {
            get
            {
                return "Sony";
            }
        }

        /// <inheritdoc/>
        public int InterfaceNumber
        {
            get
            {
                return 3;
            }
        }

        /// <inheritdoc/>
        public ushort UsagePage
        {
            get
            {
                return 0x01;
            }
        }

        /// <inheritdoc/>
        public HidUsageId Usage
        {
            get
            {
                return HidUsageId.GamePad;
            }
        }

        /// <inheritdoc/>
        public ConnectionType BusType
        {
            get
            {
                return ConnectionType.Usb;
            }
        }
    }
}