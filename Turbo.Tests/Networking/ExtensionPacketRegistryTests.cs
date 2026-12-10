using System.Collections.Generic;
using FluentAssertions;
using Turbo.Networking.Extensions;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Networking.Capabilities;
using Turbo.Primitives.Networking.Extensions;
using Turbo.Primitives.Packets;
using Xunit;

namespace Turbo.Tests.Networking;

public class ExtensionPacketRegistryTests
{
    private readonly ExtensionPacketRegistry _registry = new();

    [Fact]
    public void A_name_is_given_a_header_of_the_plugin_space_that_its_parser_reads()
    {
        var parser = new TestParser();

        using var reg = _registry.RegisterParser("test.ask", parser);

        _registry.TryGetHeader("test.ask", out var header).Should().BeTrue();
        ExtensionPackets.IsPluginHeader(header).Should().BeTrue();
        _registry.TryGetParser(header, out var found).Should().BeTrue();
        found.Should().BeSameAs(parser);
        _registry.Headers.Should().Equal(new Dictionary<string, int> { ["test.ask"] = header });
    }

    [Fact]
    public void Two_names_never_share_a_header()
    {
        using var first = _registry.RegisterParser("test.first", new TestParser());
        using var second = _registry.RegisterSerializer(
            "test.second",
            typeof(TestComposer),
            header => new TestSerializer(header)
        );

        _registry.Headers["test.first"].Should().NotBe(_registry.Headers["test.second"]);
    }

    [Fact]
    public void A_serializer_is_built_for_the_header_its_names_parser_reads()
    {
        using var parser = _registry.RegisterParser("test.state", new TestParser());
        using var serializer = _registry.RegisterSerializer(
            "test.state",
            typeof(TestComposer),
            header => new TestSerializer(header)
        );

        _registry.TryGetSerializer(typeof(TestComposer), out var found).Should().BeTrue();
        found.Header.Should().Be(_registry.Headers["test.state"]);
        _registry.Headers.Should().ContainSingle();
    }

    [Fact]
    public void A_serializer_that_writes_a_header_of_its_own_is_refused_and_its_name_not_kept()
    {
        var act = () =>
            _registry.RegisterSerializer(
                "test.state",
                typeof(TestComposer),
                _ => new TestSerializer(20006)
            );

        act.Should().Throw<ArgumentException>().WithMessage("*\"test.state\"*20006*");
        _registry.TryGetSerializer(typeof(TestComposer), out _).Should().BeFalse();
        _registry.TryGetHeader("test.state", out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void A_packet_without_a_name_is_refused(string? name)
    {
        var parser = () => _registry.RegisterParser(name!, new TestParser());
        var serializer = () =>
            _registry.RegisterSerializer(name!, typeof(TestComposer), header => new TestSerializer(
                header
            ));

        parser.Should().Throw<ArgumentException>();
        serializer.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void RegisterParser_ForATakenName_IsRefused_AndTheFirstStays()
    {
        var first = new TestParser();
        using var reg = _registry.RegisterParser("test.ask", first);

        var act = () => _registry.RegisterParser("test.ask", new TestParser());

        act.Should().Throw<InvalidOperationException>();
        _registry.TryGetParser(_registry.Headers["test.ask"], out var kept).Should().BeTrue();
        kept.Should().BeSameAs(first);
    }

    [Fact]
    public void RegisterSerializer_ForATakenType_IsRefused_AndItsNameNotKept()
    {
        using var reg = _registry.RegisterSerializer(
            "test.state",
            typeof(TestComposer),
            header => new TestSerializer(header)
        );

        var act = () =>
            _registry.RegisterSerializer(
                "test.other",
                typeof(TestComposer),
                header => new TestSerializer(header)
            );

        act.Should().Throw<InvalidOperationException>();
        _registry.Headers.Keys.Should().Equal("test.state");
    }

    [Fact]
    public void Disposing_RemovesTheRegistration_AndTheNameWithItsLastHalf()
    {
        var parser = _registry.RegisterParser("test.state", new TestParser());
        var serializer = _registry.RegisterSerializer(
            "test.state",
            typeof(TestComposer),
            header => new TestSerializer(header)
        );
        var capability = _registry.RegisterCapability("test.extension");
        var header = _registry.Headers["test.state"];

        parser.Dispose();

        _registry.TryGetParser(header, out _).Should().BeFalse();
        _registry.TryGetHeader("test.state", out _).Should().BeTrue("its serializer still writes");

        serializer.Dispose();
        capability.Dispose();

        _registry.TryGetSerializer(typeof(TestComposer), out _).Should().BeFalse();
        _registry.TryGetHeader("test.state", out _).Should().BeFalse();
        _registry.HasCapability("test.extension").Should().BeFalse();
    }

    [Fact]
    public void A_name_gets_its_header_back_and_no_other_name_is_given_it_first()
    {
        var first = _registry.RegisterParser("test.ask", new TestParser());
        var before = _registry.Headers["test.ask"];
        first.Dispose();

        using var other = _registry.RegisterParser("test.other", new TestParser());
        using var again = _registry.RegisterParser("test.ask", new TestParser());

        _registry.Headers["test.ask"].Should().Be(before);
        _registry.Headers["test.other"].Should().NotBe(before);
    }

    [Fact]
    public void ADisposedHandle_DoesNotRemoveALaterRegistration()
    {
        var stale = _registry.RegisterParser("test.ask", new TestParser());
        stale.Dispose();
        using var current = _registry.RegisterParser("test.ask", new TestParser());

        stale.Dispose();

        _registry.TryGetParser(_registry.Headers["test.ask"], out _).Should().BeTrue();
    }

    [Fact]
    public void Changed_is_raised_when_a_name_comes_and_when_it_goes_not_for_its_second_half()
    {
        var raised = 0;
        _registry.Changed += () => raised++;

        var parser = _registry.RegisterParser("test.state", new TestParser());
        var serializer = _registry.RegisterSerializer(
            "test.state",
            typeof(TestComposer),
            header => new TestSerializer(header)
        );

        raised.Should().Be(1);

        parser.Dispose();
        raised.Should().Be(1);

        serializer.Dispose();
        raised.Should().Be(2);
    }

    [Theory]
    [InlineData("")]
    [InlineData(ClientCapabilities.PERMISSION_NODES)]
    public void RegisterCapability_WithAnEmptyOrCoreName_IsRefused(string name)
    {
        var act = () => _registry.RegisterCapability(name);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void RegisterCapability_ForATakenName_IsRefused()
    {
        using var reg = _registry.RegisterCapability("test.extension");

        var act = () => _registry.RegisterCapability("test.extension");

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Negotiate_AcceptsARegisteredName_AndRejectsUnknownOnes()
    {
        using var reg = _registry.RegisterCapability("test.extension");

        var accepted = ClientCapabilities.Negotiate(
            [
                Cap("test.extension", 9),
                Cap("not.registered", 1),
                Cap(ClientCapabilities.PERMISSION_NODES, 5),
            ],
            _registry
        );

        accepted
            .Should()
            .Equal(Cap(ClientCapabilities.PERMISSION_NODES, 1), Cap("test.extension", 1));
    }

    [Fact]
    public void Negotiate_AfterTheCapabilityIsDisposed_RejectsIt()
    {
        _registry.RegisterCapability("test.extension").Dispose();

        ClientCapabilities.Negotiate([Cap("test.extension", 1)], _registry).Should().BeEmpty();
    }

    private static ClientCapabilitySnapshot Cap(string name, int version) =>
        new() { Name = name, Version = version };

    private sealed record TestComposer : IComposer;

    private sealed record TestMessage : IMessageEvent;

    private sealed class TestParser : IParser
    {
        public IMessageEvent Parse(IClientPacket packet) => new TestMessage();
    }

    private sealed class TestSerializer(int header) : ISerializer
    {
        public int Header => header;

        public IServerPacket Serialize(IComposer message) => throw new NotSupportedException();
    }
}
