using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Turbo.Web.Api.Contracts;
using Turbo.Web.Configuration;
using Turbo.WebApi.Docs;

namespace Turbo.Web.Api;

/// <summary>
/// The public API's groups (Habbo's OpenAPI document): <c>/public/groups/{id}</c> and its
/// <c>members</c>. A group's id is its number; anything else is no group, answered as Habbo
/// answers one (<c>{"error":"not-found"}</c>, 2026-12-13).
/// </summary>
internal sealed class PublicGroupsEndpoints(PublicApiReads reads, IOptions<WebConfig> config)
{
    private const string TAG = "Groups";

    private PublicApiConfig Api => config.Value.PublicApi;

    public void Map(IEndpointRouteBuilder api)
    {
        if (!Api.Enabled)
            return;

        api.MapGet("/public/groups/{id}", GroupAsync)
            .WithApiDoc(new ApiDoc(TAG, "A group.") { Response = typeof(PublicApiGroup) });
        api.MapGet("/public/groups/{id}/members", MembersAsync)
            .WithApiDoc(
                new ApiDoc(TAG, "A group's members.") { Response = typeof(PublicApiGroupMember[]) }
            );
    }

    private async Task<IResult> GroupAsync(HttpContext http, string id, CancellationToken ct)
    {
        ApiCors.AllowOrigin(http, Api.AllowedOrigins);

        return
            TryGroupId(id, out var groupId)
            && await reads.GroupAsync(groupId, ct).ConfigureAwait(false) is { } group
            ? PublicApiResults.Json(http, group)
            : PublicApiResults.NotFound();
    }

    private async Task<IResult> MembersAsync(HttpContext http, string id, CancellationToken ct)
    {
        ApiCors.AllowOrigin(http, Api.AllowedOrigins);

        return
            TryGroupId(id, out var groupId)
            && await reads.GroupMembersAsync(groupId, ct).ConfigureAwait(false) is { } members
            ? PublicApiResults.Json(http, members)
            : PublicApiResults.NotFound();
    }

    private static bool TryGroupId(string id, out int groupId) =>
        int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out groupId);
}
