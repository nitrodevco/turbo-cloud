using Turbo.Primitives.Messages.Outgoing.FriendList;
using Turbo.Primitives.Networking;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Networking;

public class OrleansSerializationTests
{
    [Fact]
    public void MessengerComposer_RoundTripsThroughItsInterface()
    {
        IComposer original = new NewConsoleMessageMessageComposer
        {
            ChatId = 42,
            Message = "Serializer roundtrip",
            SecondsSinceSent = 3,
            MessageId = "message-1",
            ConfirmationId = 9,
            SenderId = 7,
            SenderName = "Sender",
            SenderFigure = "hr-100-61",
        };

        // Packet harnesses exercise Habbo's wire format, not the generated codecs
        // Orleans needs when the same composer crosses grain and stream boundaries.
        var decoded = HostSerializer.RoundTrip(original);

        Assert.Equal(original, Assert.IsType<NewConsoleMessageMessageComposer>(decoded));
    }
}
