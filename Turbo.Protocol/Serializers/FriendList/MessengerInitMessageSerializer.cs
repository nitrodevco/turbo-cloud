using Turbo.Primitives.Messages.Outgoing.FriendList;
using Turbo.Primitives.Packets;
using Turbo.Protocol.Serializers.FriendList.Snapshots;

namespace Turbo.Protocol.Serializers.FriendList;

internal class MessengerInitMessageSerializer(int header)
    : AbstractSerializer<MessengerInitMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, MessengerInitMessageComposer message)
    {
        packet
            .WriteInteger(message.UserFriendLimit)
            .WriteInteger(message.NormalFriendLimit)
            .WriteInteger(message.ExtendedFriendLimit)
            .WriteInteger(message.FriendCategories.Count);

        foreach (var category in message.FriendCategories)
            FriendCategorySnapshotSerializer.Serialize(packet, category);
    }
}
