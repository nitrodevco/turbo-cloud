using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Rooms;
using Turbo.Primitives.Plugins.Content;
using Turbo.Primitives.Rooms.Enums;

namespace Turbo.Admin.Content.Sections;

/// <summary>
/// The hotel's room models as plugin content (<c>content/room-models.json</c>), by name, saved
/// through <see cref="AdminRoomModelEditor"/>. A room's own floor plan is never part of it, and a
/// model rooms are built on is not taken back with its plugin.
/// </summary>
internal sealed class RoomModelContentSection(AdminRoomModelEditor editor)
    : EditorContentSection<RoomModelContentItem, RoomModelRequest>
{
    private const char ROW_END = '\n';

    public override string Name => "room-models";

    public override string Title => "Room models";

    public override int Order => 20;

    protected override string KeyOf(RoomModelContentItem item) => item.Name!;

    protected override RoomModelContentItem Normalize(RoomModelContentItem item) =>
        new(
            (item.Name ?? string.Empty).Trim() is { Length: > 0 } name
                ? name
                : throw new ArgumentException("It has no name."),
            item.DoorX ?? 0,
            item.DoorY ?? 0,
            item.DoorRotation ?? (int)Rotation.North,
            item.Enabled ?? true,
            AdminRoomModelEditor.Rows(string.Join(ROW_END, item.Model ?? []))
        );

    protected override RoomModelRequest RequestOf(RoomModelContentItem item) =>
        new(
            item.Name,
            string.Join(ROW_END, item.Model ?? []),
            item.DoorX,
            item.DoorY,
            item.DoorRotation,
            item.Enabled
        );

    protected override async Task<IReadOnlyList<(int Id, RoomModelContentItem Item)>> RowsAsync(
        IReadOnlyCollection<string>? keys,
        IReadOnlyCollection<int>? ids,
        CancellationToken ct
    ) =>
        [
            .. (await editor.ReadAsync(keys, ids, ct).ConfigureAwait(false)).Select(x =>
                (
                    x.Id,
                    new RoomModelContentItem(
                        x.Model.Name,
                        x.Model.DoorX,
                        x.Model.DoorY,
                        x.Model.DoorRotation,
                        x.Model.Enabled,
                        AdminRoomModelEditor.Rows(x.Model.Model ?? string.Empty)
                    )
                )
            ),
        ];

    protected override Task<ImmutableArray<BatchSaved>> SaveAsync(
        IReadOnlyList<BatchSave<RoomModelRequest>> items,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    ) => editor.SaveManyAsync(items, dryRun, ct);

    protected override Task<ImmutableArray<BatchSaved>> DeleteAsync(
        IReadOnlyList<int> ids,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    ) => editor.DeleteManyAsync(ids, dryRun, ct);
}
