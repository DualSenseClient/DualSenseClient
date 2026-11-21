namespace DualSenseClient.Controllers.DualSense.Audio.Linux;

/// <summary>
/// The capture-process surface <see cref="PipeWireApplicationAudioCapture"/> drives: a
/// <c>pw-record</c> child whose PipeWire node application streams link into. The production
/// implementation is <see cref="PipeWireCaptureProcess"/>; tests substitute a stub so no
/// child process is spawned.
/// </summary>
internal interface IPipeWireCaptureProcess : IDisposable
{
    /// <summary>
    /// Whether the child process is running and its reader is active.
    /// </summary>
    bool IsActive { get; }

    /// <summary>
    /// The PipeWire node id of the capture stream, valid after <see cref="Start"/> succeeds.
    /// </summary>
    int NodeId { get; }

    /// <summary>
    /// The unique PipeWire node name used to find and link the capture stream.
    /// </summary>
    string NodeName { get; }

    /// <summary>
    /// The running <c>pw-record</c> process id, or zero when no child is owned.
    /// </summary>
    int ChildProcessId { get; }

    /// <summary>
    /// Starts <c>pw-record</c>, waits for its node to appear, and starts the reader. Returns
    /// <c>false</c> when the platform or tools are unavailable or the child exits early.
    /// </summary>
    bool Start();

    /// <summary>
    /// Stops the child and joins the reader. Safe to call repeatedly.
    /// </summary>
    void Stop();
}