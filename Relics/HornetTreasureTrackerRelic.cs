using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using SilksongMod.Assets;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 大黄蜂专属遗物【寻宝仪】（<see cref="RelicRarity.Rare"/>，进入 HornetRelicPool 稀有池）：
/// 纯被动标记遗物，供 <see cref="WeaverSpindle"/> 战后收集掉落体系查询：
/// 持有且未融化时，【面具碎片】与【丝轴碎片】掉率额外 +35%（超 100% 部分转化为多掉 1 个的概率），
/// 精英战【丝之心】掉率由 10% 升至 25%；由掉落体系在触发额外增益时调用 <c>Flash()</c>。
/// </summary>
public sealed class HornetTreasureTrackerRelic : ModRelicTemplate
{
    private const string AssetFileStem = "silksong_mod_relic_hornet_treasure_tracker";

    public override RelicRarity Rarity => RelicRarity.Rare;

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

    /// <summary>指定玩家是否持有生效中（未融化）的【寻宝仪】。</summary>
    public static bool IsActiveFor(Player? player)
    {
        return player?.GetRelic<HornetTreasureTrackerRelic>() is { IsMelted: false };
    }
}
