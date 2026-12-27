using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;

namespace Turbo.Database.Entities.Assets;

/// <summary>Where the asset bundles are published, as <c>bundled/...</c> under its folder.</summary>
[Table("asset_publish_targets")]
public class AssetPublishTargetEntity : PublishTargetEntity
{
    public IList<AssetPublishedFileEntity>? Files { get; set; }
}
