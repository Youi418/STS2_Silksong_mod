using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Localization;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using SilksongMod.Relics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 猎手专注（可见状态 Power，层数 = 跨战斗累计命中次数，最多 12 层）：
/// - 由 <see cref="HunterCrest"/> 的持久化专注值在战斗开始时同步而来；
/// - 6～11 层：带【织针攻击】词条的牌伤害 ×1.3；12 层：×1.5；
/// - 独立 Buff 乘区由 <see cref="LittleHornetSpatialRules.ApplyLittleHornetDamageModifiers"/> 在伤害预览与实际结算中统一应用；
/// - 单次受到 ≥10 点生命伤害时立即清零并移除本 Power。
/// 图标：优先模组 ui/combat/powers/hunter_focus_power.png，缺失时回退原版 focus_power.png 占位。
/// </summary>
public sealed class HunterFocusPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HunterFocusPowerIcon(),
            SilksongAssetPaths.VanillaHunterFocusPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HunterFocusPowerIcon(),
            SilksongAssetPaths.VanillaHunterFocusPowerIconPlaceholder));

    /// <summary>动态描述：当前专注层数（由 {Amount} 注入）与当前独立乘区倍率。</summary>
    public override LocString Description
    {
        get
        {
            LocString description = new("powers", base.Id.Entry + ".description");
            description.Add("Multiplier", HunterFocusRules.GetFocusMultiplierText(Amount));
            return description;
        }
    }
}
