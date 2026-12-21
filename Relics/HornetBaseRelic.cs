using MegaCrit.Sts2.Core.Entities.Relics;
using SilksongMod.Assets;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 新「大黄蜂（Hornet）」最小初始遗物占位：
/// - 仅作白板阶段占位说明，不挂载【佩戴】对账、不挂纹章菜单、不挂六身位/朝向/空中限制；
/// - 视觉复用现有大黄蜂遗物贴图（单一资源存放，不复制图片）；
/// - 后续重做新角色机制时在此扩展或替换。
/// </summary>
public sealed class HornetBaseRelic : ModRelicTemplate
{
    private const string AssetFileStem = "silksong_mod_relic_hornet_starter_relic";

    public override RelicRarity Rarity => RelicRarity.Starter;

    public override RelicAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.RelicTexture(AssetFileStem),
            SilksongAssetPaths.VanillaRelicIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.RelicOutlineTexture(AssetFileStem),
            SilksongAssetPaths.VanillaRelicIconOutlinePlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.RelicTexture(AssetFileStem),
            SilksongAssetPaths.VanillaRelicBigIconPlaceholder));
}
