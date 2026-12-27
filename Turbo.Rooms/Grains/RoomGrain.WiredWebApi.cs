using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Wired.WebApi;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Addons;

namespace Turbo.Rooms.Grains;

public sealed partial class RoomGrain
{
    public async Task<string?> GenerateWiredWebApiKeyAsync(
        ActionContext ctx,
        int boxId,
        bool isReadKey,
        CancellationToken ct
    )
    {
        if (
            !FurniModule.TryGetItem(RoomObjectId.Parse(boxId), out var item)
            || item.Logic is not WiredAddonVariablesWebApi addon
        )
            return null;

        // Whoever may save the box may have a key issued for it, and nobody else.
        var level = await SecurityModule.GetControllerLevelAsync(ctx);
        var (canModify, _) = WiredSystem.GetPermissions(level);

        if (
            !canModify
            || level < addon.MinimumControllerLevelToSave
            || !await MaySeeWiredWebApiKeysAsync(ctx)
        )
            return null;

        return addon.IssueKey(isReadKey);
    }

    /// <summary>
    /// Whether <paramref name="ctx"/> may see and set a Web API add-on's keys: the room's owner
    /// ("Nobody else can see the contents of this box", <c>wiredfurni.params.web_api.usage_info</c>),
    /// the server itself, and staff holding <see cref="PermissionNodes.Room.WIRED_WEB_API_KEYS_ANY"/>.
    /// Control of every room is not enough: the keys open the room from outside the hotel.
    /// </summary>
    internal async Task<bool> MaySeeWiredWebApiKeysAsync(ActionContext ctx) =>
        ctx.Origin == ActionOrigin.System
        || SecurityModule.IsOwnedBy(ctx.PlayerId)
        || await SecurityModule.HasPermissionAsync(
            ctx.PlayerId,
            PermissionNodes.Room.WIRED_WEB_API_KEYS_ANY
        );

    public Task<string?> CheckWiredWebApiKeysAsync(
        WiredWebApiOperation operation,
        string? readKey,
        string? writeKey,
        CancellationToken ct
    ) => WiredVariableAccessSystem.CheckWebApiKeysAsync(operation, readKey, writeKey, ct);

    public Task<WiredWebApiResponse> HandleWiredWebApiAsync(
        WiredWebApiRequest request,
        CancellationToken ct
    ) => WiredVariableAccessSystem.HandleWebApiAsync(request, ct);
}
