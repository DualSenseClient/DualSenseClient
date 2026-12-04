using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using DualSenseClient.Hid.Interop;
using DualSenseClient.Logging;

namespace DualSenseClient.Hid;

/// <summary>
/// Provides read/write access to a HID device over HIDAPI.
/// </summary>
public interface IHidDevice : IDisposable
{
    /// <summary>
    /// USB vendor ID.
    /// </summary>
    ushort VendorId { get; }

    /// <summary>
    /// USB product ID.
    /// </summary>
    ushort ProductId { get; }

    /// <summary>
    /// Platform device path used to open this device.
    /// </summary>
    string DevicePath { get; }

    /// <summary>
    /// Reads an input report with a timeout.
    /// </summary>
    int Read(byte[] buffer, int offset, int count, int timeoutMs);

    /// <summary>
    /// Reads an input report asynchronously (infinite timeout).
    /// </summary>
    Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct);

    /// <summary>
    /// Writes an output report.
    /// </summary>
    int Write(byte[] buffer, int offset, int count);

    /// <summary>
    /// Gets a feature report from the device.
    /// </summary>
    byte[] GetFeatureReport(byte reportId, int bufferSize = 64);

    /// <summary>
    /// Tries to get a feature report without treating an unsupported report as an error.
    /// Intended for best-effort interface probes.
    /// </summary>
    /// <param name="reportId">Report ID to request.</param>
    /// <param name="bufferSize">Size of the report buffer, including the report ID.</param>
    /// <param name="report">The returned report, or an empty array when the request failed.</param>
    /// <returns><c>true</c> when the device answered; otherwise, <c>false</c>.</returns>
    bool TryGetFeatureReport(byte reportId, int bufferSize, out byte[] report)
    {
        try
        {
            report = GetFeatureReport(reportId, bufferSize);
            return true;
        }
        catch (HidException)
        {
            report = [];
            return false;
        }
    }

    /// <summary>
    /// Sends a feature report to the device.
    /// </summary>
    void SendFeatureReport(byte[] buffer, int offset, int count);

    /// <summary>
    /// Gets the human-readable product name.
    /// </summary>
    string GetProductName();

    /// <summary>
    /// Gets whether the device appears to be actively connected.
    /// Performs a probe read — may be slow.
    /// </summary>
    bool IsConnected { get; }
}

/// <summary>
/// HIDAPI-backed HID device implementation.
/// </summary>
public sealed class HidDevice : IHidDevice
{
    /// <summary>
    /// Logger instance.
    /// </summary>
    private static readonly DualSenseClientLogger _log = DualSenseClientLogger.For("HidDevice");

    /// <summary>
    /// The unmanaged native HID device handle, or <c>null</c> when the device is closed.
    /// </summary>
    private unsafe HidDeviceHandle* _device;

    /// <summary>
    /// Non-zero once the device has been disposed.
    /// </summary>
    private int _disposed;

    /// <summary>
    /// Serializes input reads. HIDAPI's Windows backend keeps one OVERLAPPED read and one
    /// pending-read flag per handle, so only one read may be in flight at a time.
    /// </summary>
    private readonly Lock _readSync = new Lock();

    /// <summary>
    /// Serializes output writes. HIDAPI reuses one write OVERLAPPED and one scratch
    /// buffer per handle, so only one write may be in flight at a time.
    /// </summary>
    private readonly Lock _writeSync = new Lock();

    /// <summary>
    /// Serializes feature-report and product-string control transfers. They use their own
    /// HIDAPI state, so they must not wait behind a blocking input read.
    /// </summary>
    private readonly Lock _featureSync = new Lock();

    /// <summary>
    /// Keeps the native handle open for the duration of every I/O call and excludes new
    /// calls while <see cref="Dispose"/> closes it. Readers (all I/O) run concurrently;
    /// the writer is disposal.
    /// </summary>
    private readonly ReaderWriterLockSlim _lifecycle = new ReaderWriterLockSlim(LockRecursionPolicy.NoRecursion);

    /// <summary>
    /// Stopwatch timestamp of the last slow-I/O diagnostic, used to rate-limit the log.
    /// </summary>
    private long _lastIoDiagnosticsTimestamp;

    /// <summary>
    /// Opens a HID device by its platform path.
    /// </summary>
    /// <param name="path">The platform device path.</param>
    /// <exception cref="HidException">Thrown when hid_open_path fails.</exception>
    internal unsafe HidDevice(string path)
    {
        DevicePath = path;

        int byteCount = Encoding.UTF8.GetByteCount(path);
        byte* pathPtr = stackalloc byte[byteCount + 1];
        fixed (char* src = path)
        {
            Encoding.UTF8.GetBytes(src, path.Length, pathPtr, byteCount);
        }

        pathPtr[byteCount] = 0;

        _device = HidApi.OpenPath(pathPtr);

        if (_device == null)
        {
            string error = HidApi.GetError();

            // The caller owns the failure report: enumeration probes open every
            // paired-but-unreachable Bluetooth node on each poll, so logging here
            // at Error would flood the log. Real opens are reported by the scanner.
            _log.Debug($"hid_open_path failed for '{path}': {error}");
            throw new HidException($"hid_open_path failed for '{path}': {error}");
        }

        HidDeviceInfoNative* info = HidApi.GetDeviceInfo(_device);
        if (info != null)
        {
            VendorId = info->VendorId;
            ProductId = info->ProductId;
        }

        _log.Debug($"Opened HID device '{path}' (VID=0x{VendorId:X4}, PID=0x{ProductId:X4})");
    }

    // ── Read ────────────────────────────────────────────────────

    /// <inheritdoc/>
    public int Read(byte[] buffer, int offset, int count, int timeoutMs)
    {
        _lifecycle.EnterReadLock();
        try
        {
            lock (_readSync)
            {
                ObjectDisposedException.ThrowIf(_disposed == 1, this);

                int result;
                string error = string.Empty;
                unsafe
                {
                    fixed (byte* buf = &buffer[offset])
                    {
                        result = HidApi.ReadTimeout(_device, buf, (nuint)count, timeoutMs);
                    }

                    if (result < 0)
                    {
                        // hid_error() can still say "Success" after a failed read on
                        // Linux; HIDAPI stores read failures in hid_read_error().
                        error = HidApi.GetReadError(_device);
                    }
                }

                if (result < 0)
                {
                    // A failed read is the normal symptom of a disconnected controller;
                    // the read loop reports it at the appropriate level. Keep the native
                    // error text on the exception so the caller can log the cause.
                    _log.Debug($"hid_read_timeout failed on '{DevicePath}': {error}");
                    throw new HidException($"hid_read_timeout failed on '{DevicePath}': {error}");
                }

                if (_log.IsEnabled(LogLevel.Trace))
                {
                    _log.Trace($"Read {result} byte(s) from '{DevicePath}'");
                }

                return result;
            }
        }
        finally
        {
            _lifecycle.ExitReadLock();
        }
    }

    /// <inheritdoc/>
    public Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct)
    {
        if (ct.IsCancellationRequested)
        {
            return Task.FromCanceled<int>(ct);
        }

        return Task.Run(() => Read(buffer, offset, count, -1), ct);
    }

    // ── Write / Output Report ──────────────────────────────────

    /// <inheritdoc/>
    public int Write(byte[] buffer, int offset, int count)
    {
        _lifecycle.EnterReadLock();
        try
        {
            lock (_writeSync)
            {
                ObjectDisposedException.ThrowIf(_disposed == 1, this);

                long nativeStarted = Stopwatch.GetTimestamp();
                int result;
                string error = string.Empty;
                unsafe
                {
                    fixed (byte* buf = &buffer[offset])
                    {
                        result = HidApi.Write(_device, buf, (nuint)count);
                    }

                    if (result < 0)
                    {
                        error = HidApi.GetError(_device);
                    }
                }

                double nativeMs = ElapsedMilliseconds(nativeStarted);
                if (nativeMs > 5.0)
                {
                    LogSlowIo($"HID write to '{DevicePath}' took {nativeMs:F1} ms natively");
                }

                if (result < 0)
                {
                    _log.Error($"hid_write failed on '{DevicePath}': {error}");
                    throw new HidException($"hid_write failed: {error}");
                }

                if (_log.IsEnabled(LogLevel.Trace))
                {
                    _log.Trace($"Wrote {result} byte(s) to '{DevicePath}'");
                }

                return result;
            }
        }
        finally
        {
            _lifecycle.ExitReadLock();
        }
    }

    // ── Feature Reports ────────────────────────────────────────

    /// <inheritdoc/>
    public byte[] GetFeatureReport(byte reportId, int bufferSize = 64)
    {
        _lifecycle.EnterReadLock();
        try
        {
            lock (_featureSync)
            {
                ObjectDisposedException.ThrowIf(_disposed == 1, this);

                byte[] buffer = new byte[bufferSize];
                buffer[0] = reportId;

                int result;
                string error = string.Empty;
                unsafe
                {
                    fixed (byte* buf = buffer)
                    {
                        result = HidApi.GetFeatureReport(_device, buf, (nuint)bufferSize);
                    }

                    if (result < 0)
                    {
                        error = HidApi.GetError(_device);
                    }
                }

                if (result < 0)
                {
                    _log.Error($"hid_get_feature_report(0x{reportId:X2}) failed on '{DevicePath}': {error}");
                    throw new HidException($"hid_get_feature_report(0x{reportId:X2}) failed: {error}");
                }

                _log.Trace($"GetFeatureReport(0x{reportId:X2}) returned {result} byte(s) from '{DevicePath}'");
                return buffer[..result];
            }
        }
        finally
        {
            _lifecycle.ExitReadLock();
        }
    }

    /// <inheritdoc/>
    public bool TryGetFeatureReport(byte reportId, int bufferSize, out byte[] report)
    {
        _lifecycle.EnterReadLock();
        try
        {
            lock (_featureSync)
            {
                ObjectDisposedException.ThrowIf(_disposed == 1, this);

                byte[] buffer = new byte[bufferSize];
                buffer[0] = reportId;

                int result;
                unsafe
                {
                    fixed (byte* buf = buffer)
                    {
                        result = HidApi.GetFeatureReport(_device, buf, (nuint)bufferSize);
                    }
                }

                if (result < 0)
                {
                    report = [];
                    return false;
                }

                _log.Trace($"TryGetFeatureReport(0x{reportId:X2}) returned {result} byte(s) from '{DevicePath}'");
                report = buffer[..result];
                return true;
            }
        }
        finally
        {
            _lifecycle.ExitReadLock();
        }
    }

    /// <inheritdoc/>
    public void SendFeatureReport(byte[] buffer, int offset, int count)
    {
        _lifecycle.EnterReadLock();
        try
        {
            lock (_featureSync)
            {
                ObjectDisposedException.ThrowIf(_disposed == 1, this);

                int result;
                string error = string.Empty;
                unsafe
                {
                    fixed (byte* buf = &buffer[offset])
                    {
                        result = HidApi.SendFeatureReport(_device, buf, (nuint)count);
                    }

                    if (result < 0)
                    {
                        error = HidApi.GetError(_device);
                    }
                }

                if (result < 0)
                {
                    _log.Error($"hid_send_feature_report(0x{buffer[offset]:X2}) failed on '{DevicePath}': {error}");
                    throw new HidException($"hid_send_feature_report(0x{buffer[offset]:X2}) failed: {error}");
                }

                _log.Trace($"SendFeatureReport wrote {count} byte(s) to '{DevicePath}'");
            }
        }
        finally
        {
            _lifecycle.ExitReadLock();
        }
    }

    // ── Info ─────────────────────────────────────────────────────

    /// <inheritdoc/>
    public unsafe string GetProductName()
    {
        _lifecycle.EnterReadLock();
        try
        {
            lock (_featureSync)
            {
                ObjectDisposedException.ThrowIf(_disposed == 1, this);

                string name;
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                {
                    char* buf = stackalloc char[256];
                    int result = HidApi.GetProductString(_device, (IntPtr)buf, 256);
                    name = result < 0 ? string.Empty : HidStringMarshal.BufferToString((IntPtr)buf, result);
                }
                else
                {
                    // Linux wchar_t is 4 bytes (UTF-32), unlike Windows UTF-16.
                    int* buf = stackalloc int[256];
                    int result = HidApi.GetProductString(_device, (IntPtr)buf, 256);
                    name = result < 0 ? string.Empty : HidStringMarshal.BufferToString((IntPtr)buf, result);
                }

                if (string.IsNullOrEmpty(name))
                {
                    name = "Unknown";
                }

                _log.Trace($"GetProductName on '{DevicePath}': \"{name}\"");
                return name;
            }
        }
        finally
        {
            _lifecycle.ExitReadLock();
        }
    }

    /// <inheritdoc/>
    public ushort VendorId { get; init; }

    /// <inheritdoc/>
    public ushort ProductId { get; init; }

    /// <inheritdoc/>
    public string DevicePath { get; init; }

    // ── Connection Check ────────────────────────────────────────

    /// <inheritdoc/>
    public bool IsConnected
    {
        get
        {
            _lifecycle.EnterReadLock();
            try
            {
                lock (_readSync)
                {
                    ObjectDisposedException.ThrowIf(_disposed == 1, this);

                    byte[] buffer = new byte[64];
                    int read;
                    unsafe
                    {
                        fixed (byte* buf = buffer)
                        {
                            read = HidApi.ReadTimeout(_device, buf, (nuint)buffer.Length, 200);
                        }
                    }

                    if (read <= 0)
                    {
                        _log.Trace($"IsConnected on '{DevicePath}': false (read returned {read})");
                        return false;
                    }

                    for (int i = 0; i < read; i++)
                    {
                        if (buffer[i] != 0)
                        {
                            _log.Trace($"IsConnected on '{DevicePath}': true");
                            return true;
                        }
                    }

                    _log.Trace($"IsConnected on '{DevicePath}': false (all zeros)");
                    return false;
                }
            }
            finally
            {
                _lifecycle.ExitReadLock();
            }
        }
    }

    /// <summary>
    /// Converts a stopwatch timestamp delta to milliseconds.
    /// </summary>
    /// <param name="startedTimestamp">The timestamp taken before the operation.</param>
    /// <returns>The elapsed time in milliseconds.</returns>
    private static double ElapsedMilliseconds(long startedTimestamp) => (Stopwatch.GetTimestamp() - startedTimestamp) * 1000.0 / Stopwatch.Frequency;

    /// <summary>
    /// Logs one slow-I/O diagnostic at most once per second so a persistently slow link
    /// cannot flood the log.
    /// </summary>
    /// <param name="message">The diagnostic message.</param>
    private void LogSlowIo(string message)
    {
        long now = Stopwatch.GetTimestamp();
        if (_lastIoDiagnosticsTimestamp != 0 && now - _lastIoDiagnosticsTimestamp < Stopwatch.Frequency)
        {
            return;
        }

        _lastIoDiagnosticsTimestamp = now;
        _log.Debug(message);
    }

    // ── Dispose ─────────────────────────────────────────────────

    /// <inheritdoc/>
    public void Dispose()
    {
        // The write lock excludes every in-flight read and write, so HIDAPI's CancelIo
        // cannot race a pending operation on the handle.
        _lifecycle.EnterWriteLock();
        try
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            _log.Debug($"Closing HID device '{DevicePath}'");

            unsafe
            {
                if (_device != null)
                {
                    HidApi.Close(_device);
                }

                _device = null;
            }
        }
        finally
        {
            _lifecycle.ExitWriteLock();
        }
    }
}