using DualSenseClient.Controllers.DualSense.Audio;
using DualSenseClient.Controllers.DualSense.Audio.Linux;

namespace DualSenseClient.Tests.Controllers.DualSense.Audio.Linux;

/// <summary>
/// Covers <see cref="PipeWireApplicationAudioCapture"/> start decisions with stubbed graph,
/// process-table, capture-process, and link primitives: a running program with no linkable
/// output streams must not report success, while one linkable stream must.
/// </summary>
[TestFixture]
public sealed class PipeWireApplicationAudioCaptureTests
{
    private const string Selector = "/usr/bin/myapp";

    private const int ProcessId = 1234;

    private const int StreamNodeId = 77;

    private const string StreamNodeName = "myapp-stream";

    private const int CaptureNodeId = 4242;

    private const string CaptureNodeName = "test-capture";

    [Test]
    public void Start_AppNotRunning_ReturnsFalseWithoutCreatingACapture()
    {
        using DualSenseAudioForwarder forwarder = new DualSenseAudioForwarder(null, null);
        using PipeWireApplicationAudioCapture capture = new PipeWireApplicationAudioCapture(
            Selector,
            forwarder,
            static () => true,
            static () => CreateGraph(),
            static () => new Dictionary<int, LinuxProcessInfo>(),
            static _ =>
            {
                Assert.Fail("no capture process may be spawned when nothing matches");
                throw new InvalidOperationException("unreachable");
            },
            static (_, _, _, _) =>
            {
                Assert.Fail("no link may be attempted when nothing matches");
                return false;
            });

        Assert.Multiple(() =>
        {
            Assert.That(capture.Start(), Is.False, "an application that is not running cannot be captured");
            Assert.That(capture.IsActive, Is.False);
        });
    }

    [Test]
    public void Start_ProcessRunningButNoStreams_ReturnsFalseWithoutCreatingACapture()
    {
        using DualSenseAudioForwarder forwarder = new DualSenseAudioForwarder(null, null);
        using PipeWireApplicationAudioCapture capture = new PipeWireApplicationAudioCapture(
            Selector,
            forwarder,
            static () => true,
            static () => CreateGraph(),
            static () => CreateProcesses(),
            static _ =>
            {
                Assert.Fail("no capture process may be spawned when the application has no output streams");
                throw new InvalidOperationException("unreachable");
            },
            static (_, _, _, _) =>
            {
                Assert.Fail("no link may be attempted when the application has no output streams");
                return false;
            });

        Assert.Multiple(() =>
        {
            Assert.That(capture.Start(), Is.False, "a running application with no output streams links nothing");
            Assert.That(capture.IsActive, Is.False, "an unlinked capture must not report active");
        });
    }

    [Test]
    public void Start_OneLinkableStream_ReturnsTrueAndPublishesTheCapture()
    {
        using DualSenseAudioForwarder forwarder = new DualSenseAudioForwarder(null, null);
        StubCaptureProcess stub = new StubCaptureProcess(CaptureNodeId, CaptureNodeName, true);
        List<(int OutputNodeId, string OutputNodeName, int InputNodeId, string InputNodeName)> links =
            new List<(int OutputNodeId, string OutputNodeName, int InputNodeId, string InputNodeName)>();
        using PipeWireApplicationAudioCapture capture = new PipeWireApplicationAudioCapture(
            Selector,
            forwarder,
            static () => true,
            static () => CreateGraph(CreateStreamNode()),
            static () => CreateProcesses(),
            _ => stub,
            (outputNodeId, outputNodeName, inputNodeId, inputNodeName) =>
            {
                links.Add((outputNodeId, outputNodeName, inputNodeId, inputNodeName));
                return true;
            });

        Assert.Multiple(() =>
        {
            Assert.That(capture.Start(), Is.True, "a linkable stream must start the capture");
            Assert.That(capture.IsActive, Is.True, "a linked capture is active");
            Assert.That(capture.CaptureNodeName, Is.EqualTo(CaptureNodeName), "the capture is published");
            Assert.That(links, Has.Count.EqualTo(1), "the stream is linked once");
            Assert.That(links[0].OutputNodeId, Is.EqualTo(StreamNodeId));
            Assert.That(links[0].OutputNodeName, Is.EqualTo(StreamNodeName));
            Assert.That(links[0].InputNodeId, Is.EqualTo(CaptureNodeId));
            Assert.That(links[0].InputNodeName, Is.EqualTo(CaptureNodeName));
            Assert.That(stub.Disposed, Is.False, "a linked capture is kept, not disposed");
        });
    }

    [Test]
    public void Start_StreamsExistButLinkFails_ReturnsFalseAndDisposesTheCapture()
    {
        using DualSenseAudioForwarder forwarder = new DualSenseAudioForwarder(null, null);
        StubCaptureProcess stub = new StubCaptureProcess(CaptureNodeId, CaptureNodeName, true);
        using PipeWireApplicationAudioCapture capture = new PipeWireApplicationAudioCapture(
            Selector,
            forwarder,
            static () => true,
            static () => CreateGraph(CreateStreamNode()),
            static () => CreateProcesses(),
            _ => stub,
            static (_, _, _, _) => false);

        Assert.Multiple(() =>
        {
            Assert.That(capture.Start(), Is.False, "a stream that cannot be linked must not report success");
            Assert.That(capture.IsActive, Is.False, "an unlinked capture must not report active");
            Assert.That(stub.StartCalled, Is.True, "the link is attempted before giving up");
            Assert.That(stub.Disposed, Is.True, "the fresh capture is torn down instead of published");
            Assert.That(capture.CaptureNodeName, Is.Empty, "no capture is published after a failed start");
        });
    }

    /// <summary>
    /// Creates a graph holding the given nodes.
    /// </summary>
    private static PipeWireGraph CreateGraph(params PipeWireNode[] nodes) => new PipeWireGraph(null, new List<PipeWireNode>(nodes));

    /// <summary>
    /// Creates a process table holding the selected application process.
    /// </summary>
    private static Dictionary<int, LinuxProcessInfo> CreateProcesses()
    {
        return new Dictionary<int, LinuxProcessInfo>
        {
            [ProcessId] = new LinuxProcessInfo(ProcessId, 1, Selector, "myapp")
        };
    }

    /// <summary>
    /// Creates the application's output-stream node.
    /// </summary>
    private static PipeWireNode CreateStreamNode() =>
        new PipeWireNode(StreamNodeId, StreamNodeName, "Stream/Output/Audio", "myapp", "myapp", "Playback", ProcessId);

    /// <summary>
    /// A stub capture process recording its lifecycle instead of spawning
    /// <c>pw-record</c>.
    /// </summary>
    private sealed class StubCaptureProcess : IPipeWireCaptureProcess
    {
        private readonly bool _startResult;
        private bool _isActive;
        private bool _disposed;

        /// <summary>
        /// Creates a stub exposing the given node identity and start outcome.
        /// </summary>
        /// <param name="nodeId">The capture node id reported to the link step.</param>
        /// <param name="nodeName">The capture node name reported to the link step.</param>
        /// <param name="startResult">The result <see cref="Start"/> reports.</param>
        public StubCaptureProcess(int nodeId, string nodeName, bool startResult)
        {
            NodeId = nodeId;
            NodeName = nodeName;
            _startResult = startResult;
        }

        /// <inheritdoc/>
        public bool IsActive
        {
            get
            {
                return _isActive;
            }
        }

        /// <inheritdoc/>
        public int NodeId { get; }

        /// <inheritdoc/>
        public string NodeName { get; }

        /// <inheritdoc/>
        public int ChildProcessId
        {
            get
            {
                return 0;
            }
        }

        /// <summary>
        /// Whether <see cref="Start"/> was invoked.
        /// </summary>
        public bool StartCalled { get; private set; }

        /// <summary>
        /// Whether the stub was disposed.
        /// </summary>
        public bool Disposed
        {
            get
            {
                return _disposed;
            }
        }

        /// <inheritdoc/>
        public bool Start()
        {
            StartCalled = true;
            _isActive = _startResult && !_disposed;
            return _isActive;
        }

        /// <inheritdoc/>
        public void Stop() => _isActive = false;

        /// <inheritdoc/>
        public void Dispose()
        {
            _disposed = true;
            _isActive = false;
        }
    }
}