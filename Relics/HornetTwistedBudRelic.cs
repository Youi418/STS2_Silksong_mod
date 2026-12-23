using MegaCrit.Sts2.Core.Entities.Relics;
using SilksongMod.Assets;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 首战可选遗物【畸芽】（<see cref="RelicRarity.Event"/>，不进常规遗物池、商店与随机遗物生成；无战斗数值加成）：
/// 女巫纹章任务链信物——由 <see cref="WeaverSpindle"/> 在大黄蜂整局第 1 场可给奖励的战斗结束后
/// 通过 <c>Room.AddExtraReward</c> 追加 1 次可选 <c>RelicReward</c>（玩家可不拿；
/// <see cref="WeaverSpindle.TwistedBudOffered"/> 保证整局仅提供 1 次）。
/// 持有畸芽并完成织巢礼拜堂（三教堂）后，下一个合格 ? 事件将被定向为「重生仪式」（<c>HornetParasiteCurseEvent</c>），
/// 可将畸芽交给灰根换取任务诅咒牌【寄生诅咒】。
/// </summary>
public sealed class HornetTwistedBudRelic : ModRelicTemplate
{
    private const string AssetFileStem = "silksong_mod_relic_hornet_twisted_bud_relic";

    public override RelicRarity Rarity => RelicRarity.Event;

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
