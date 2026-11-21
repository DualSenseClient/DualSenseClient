using DualSenseClient.Controllers.DualSense.Audio;
using DualSenseClient.Controllers.DualSense.Audio.Linux;

namespace DualSenseClient.Tests.Controllers.DualSense.Audio.Linux;

/// <summary>
/// Covers the pure topology lookups used by the Linux capture sources. The process-backed
/// <c>pw-dump</c>/<c>pw-link</c> calls are exercised by the manual PipeWire smoke test.
/// </summary>
public class PipeWireAudioTopologyTests
{
    private const string GraphJson = """
                                     [
                                       { "id": 31, "type": "PipeWire:Interface:Metadata",
                                         "metadata": [ { "key": "default.audio.sink", "value": { "name": "alsa_output.test" } } ] },
                                       { "id": 56, "type": "PipeWire:Interface:Node",
                                         "info": { "props": { "media.class": "Audio/Sink", "node.name": "alsa_output.test" } } }
                                     ]
                                     """;

    [Test]
    public void TryGetDefaultSink_KnownMetadata_ReturnsTheSinkNameAndNodeId()
    {
        PipeWireGraph graph = ParseGraph();

        bool found = PipeWireAudioTopology.TryGetDefaultSink(graph, out string sinkName, out int sinkNodeId);

        Assert.Multiple(() =>
        {
            Assert.That(found, Is.True);
            Assert.That(sinkName, Is.EqualTo("alsa_output.test"));
            Assert.That(sinkNodeId, Is.EqualTo(56));
        });
    }

    [Test]
    public void TryGetDefaultSink_MissingMetadata_ReturnsFalse()
    {
        PipeWireGraph? graph = PipeWireDump.TryParse("[]");

        bool found = PipeWireAudioTopology.TryGetDefaultSink(graph, out string sinkName, out int sinkNodeId);

        Assert.Multiple(() =>
        {
            Assert.That(found, Is.False);
            Assert.That(sinkName, Is.Empty);
            Assert.That(sinkNodeId, Is.Zero);
        });
    }

    [Test]
    public void ContainsLink_CaptureNodeLinked_ReturnsTrue()
    {
        const string listing = """
                               60 alsa_output.test:monitor_FL
                               78   |->   73 review-link-test:input_FL
                               61 alsa_output.test:monitor_FR
                               79   |->   74 review-link-test:input_FR
                               """;

        Assert.That(PipeWireAudioTopology.ContainsLink(listing, "alsa_output.test", "review-link-test"), Is.True);
    }

    [Test]
    public void ContainsLink_SimilarNodeName_ReturnsFalse()
    {
        const string listing = """
                               60 alsa_output.test:monitor_FL
                               78   |->   73 review-link-test:input_FL
                               """;

        Assert.That(PipeWireAudioTopology.ContainsLink(listing, "alsa_output.test", "review-link"), Is.False);
    }

    [Test]
    public void ContainsLink_NoLinks_ReturnsFalse()
    {
        const string listing = """
                               60 alsa_output.test:monitor_FL
                               61 alsa_output.test:monitor_FR
                               """;

        Assert.That(PipeWireAudioTopology.ContainsLink(listing, "alsa_output.test", "review-link-test"), Is.False);
    }

    [Test]
    public void ContainsLink_TwoStreamsOnlyOneLinked_ReturnsFalseForMissingSource()
    {
        const string listing = """
                               60 stream-a:output_FL
                               78   |->   73 capture:input_FL
                               61 stream-b:output_FL
                               """;

        Assert.Multiple(() =>
        {
            Assert.That(PipeWireAudioTopology.ContainsLink(listing, "stream-b", "capture"), Is.False);
            Assert.That(PipeWireAudioTopology.ContainsLink(listing, "stream-a", "capture"), Is.True);
        });
    }

    [Test]
    public void WaitForLink_FirstListingEmptySecondContainsLink_ReturnsTrue()
    {
        const string listing = """
                               60 alsa_output.test:monitor_FL
                               78   |->   73 review-link-test:input_FL
                               """;
        string[] listings = [string.Empty, listing];
        int reads = 0;

        bool verified = PipeWireAudioTopology.WaitForLink(
            () => listings[Math.Min(reads++, listings.Length - 1)],
            "alsa_output.test",
            "review-link-test",
            3,
            0);

        Assert.Multiple(() =>
        {
            Assert.That(verified, Is.True);
            Assert.That(reads, Is.EqualTo(2));
        });
    }

    [Test]
    public void WaitForLink_LinkNeverAppears_ReturnsFalse()
    {
        const string listing = """
                               60 alsa_output.test:monitor_FL
                               61 alsa_output.test:monitor_FR
                               """;
        int reads = 0;

        bool verified = PipeWireAudioTopology.WaitForLink(
            () =>
            {
                reads++;
                return listing;
            },
            "alsa_output.test",
            "review-link-test",
            3,
            0);

        Assert.Multiple(() =>
        {
            Assert.That(verified, Is.False);
            Assert.That(reads, Is.EqualTo(3));
        });
    }

    [Test]
    public void TryLinkNodes_RetriesVerificationBeforeFailing()
    {
        const string unlinked = """
                                60 alsa_output.test:monitor_FL
                                61 alsa_output.test:monitor_FR
                                """;
        const string linked = """
                              60 alsa_output.test:monitor_FL
                              78   |->   73 review-link-test:input_FL
                              """;
        string[] listings = [unlinked, linked];
        int reads = 0;

        bool result = PipeWireAudioTopology.TryLinkNodes(
            int.MaxValue,
            "alsa_output.test",
            int.MaxValue - 1,
            "review-link-test",
            () => listings[Math.Min(reads++, listings.Length - 1)],
            0);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.True);
            Assert.That(reads, Is.EqualTo(2));
        });
    }

    [Test]
    public void TryLinkNodes_ListingUnreadable_ReturnsFalse()
    {
        int reads = 0;

        bool result = PipeWireAudioTopology.TryLinkNodes(
            int.MaxValue,
            "alsa_output.test",
            int.MaxValue - 1,
            "review-link-test",
            () =>
            {
                reads++;
                return null;
            },
            0);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.False);
            Assert.That(reads, Is.EqualTo(3));
        });
    }

    [Test]
    public void FindNodeName_ExistingId_ReturnsName()
    {
        PipeWireGraph graph = ParseGraph();

        Assert.That(graph.FindNodeName(56), Is.EqualTo("alsa_output.test"));
    }

    [Test]
    public void FindNodeName_UnknownId_ReturnsNull()
    {
        PipeWireGraph graph = ParseGraph();

        Assert.That(graph.FindNodeName(999), Is.Null);
    }

    private static PipeWireGraph ParseGraph()
    {
        PipeWireGraph? graph = PipeWireDump.TryParse(GraphJson);
        Assert.That(graph, Is.Not.Null, "the fixture must parse");
        return graph!;
    }
}