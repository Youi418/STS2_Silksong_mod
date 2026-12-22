using MegaCrit.Sts2.Core.Entities.Relics;
using SilksongMod.Assets;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 新「大黄蜂（Hornet）」旧占位初始遗物（Batch 1 过渡壳）：
/// Batch 2 起全局战斗钩子已迁入【织者纺锤】<see cref="WeaverSpindle"/>，
/// 本类仅保留注册与视觉路径以兼容已有 ModelId，不再提供任何机制效果。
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
