using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Localization;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂（Hornet）猎手专注可见状态 Power（层数 = 跨战斗累计专注，最多 12 层）：
/// - 由 <see cref="HornetHunterCrest.FocusHits"/> 在战斗开始时同步而来；
/// - 每打出 1 张带【织针】词条的攻击牌 +1 层；
/// - 6～11 层此类牌伤害 ×1.3，12 层 ×1.5；猎手缚丝后的下张攻击牌增伤翻倍（×1.6 / ×2.0）；
/// - 受到任意生命伤害（实际掉血 &gt; 0）立即清零并移除。
/// 图标优先模组 ui/combat/powers/hunter_focus_power.png，缺失时回退原版 focus_power.png 占位。
/// </summary>
public sealed class HornetHunterFocusPower : ModPowerTemplate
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

    /// <summary>动态描述：当前专注层数（{Amount}）与当前独立乘区倍率（{Multiplier}）。</summary>
    public override LocString Description
    {
        get
        {
            LocString description = new("powers", base.Id.Entry + ".description");
            description.Add("Multiplier", HornetHunterFocusRules.GetFocusMultiplierText(Amount));
            return description;
        }
    }
}
