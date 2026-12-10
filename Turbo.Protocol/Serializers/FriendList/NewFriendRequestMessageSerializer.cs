using Turbo.Primitives.Messages.Outgoing.FriendList;
using Turbo.Primitives.Packets;
using Turbo.Protocol.Serializers.FriendList.Snapshots;

namespace Turbo.Protocol.Serializers.FriendList;

internal class NewFriendRequestMessageSerializer(int header)
    : AbstractSerializer<NewFriendRequestMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, NewFriendRequestMessageComposer message)
    {
        FriendRequestSnapshotSerializer.Serialize(packet, message.Request);
    }
}
