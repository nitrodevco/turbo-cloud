using Turbo.Primitives.Gamedata.Snapshots;

namespace Turbo.Admin.Api.Contracts;

/// <summary>
/// The gamedata pages' summary, which each waits on: the newest of Habbo's releases, texts and
/// variables and whether each was taken in, whether the signed-in staff member may change any of
/// it, and where clients load the files from (<see cref="GamedataFilesResponse"/>).
/// </summary>
public sealed record GamedataStatusResponse(
    HabboReleaseSnapshot? LatestRelease,
    HabboTextVersionSnapshot? LatestTexts,
    HabboProductVersionSnapshot? LatestProducts,
    HabboFigureVersionSnapshot? LatestFigures,
    HabboVariableVersionSnapshot? LatestVariables,
    bool CanManage,
    string? PublicUrl
);
