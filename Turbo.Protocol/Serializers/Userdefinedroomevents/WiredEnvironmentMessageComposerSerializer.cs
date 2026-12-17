using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Packets;

namespace Turbo.Protocol.Serializers.Userdefinedroomevents;

internal class WiredEnvironmentMessageComposerSerializer(int header)
    : AbstractSerializer<WiredEnvironmentMessageComposer>(header)
{
    protected override void Serialize(IServerPacket packet, WiredEnvironmentMessageComposer message)
    {
        packet.WriteBoolean(message.HasClickUserWired);
        packet.WriteInteger(message.EnabledAchievements.Length);

        foreach (var name in message.EnabledAchievements)
            packet.WriteString(name);

        packet.WriteInteger(message.UiInputPaths.Length);

        foreach (var path in message.UiInputPaths)
            packet.WriteString(path);

        packet.WriteBoolean(message.ShowUiSafetyWarning);
    }
}
