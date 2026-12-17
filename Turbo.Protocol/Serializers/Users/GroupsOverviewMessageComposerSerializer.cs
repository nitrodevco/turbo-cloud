using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Packets;
using Turbo.Primitives.Texts;
using Turbo.Protocol.Serializers.Users.Data;

namespace Turbo.Protocol.Serializers.Users;

internal class GroupsOverviewMessageComposerSerializer(int header)
    : AbstractSerializer<GroupsOverviewMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, GroupsOverviewMessageComposer message)
    {
        packet
            .WriteInteger(message.RequestId)
            .WriteInteger((int)message.Result)
            .WriteInteger((int)message.Category)
            .WriteInteger(message.PageIndex)
            .WriteInteger(message.PageSize)
            .WriteString(message.Query)
            .WriteInteger(message.TotalEntries)
            .WriteInteger(message.Entries.Length);

        foreach (var entry in message.Entries)
        {
            GuildOverviewSerializer.Serialize(packet, entry.Guild);

            switch (message.Category)
            {
                case GuildOverviewCategoryType.Invitations:
                    packet
                        .WriteInteger(entry.InvitationId)
                        .WriteInteger(entry.InviterId)
                        .WriteString(entry.InviterName);
                    break;
                case GuildOverviewCategoryType.Trending:
                    packet.WriteInteger(entry.Score);
                    break;
                case GuildOverviewCategoryType.New:
                    packet.WriteString(ClientDates.Format(entry.CreatedAt));
                    break;
            }
        }
    }
}
