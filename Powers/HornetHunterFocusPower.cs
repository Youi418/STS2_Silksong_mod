using System;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Localization;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂（Hornet）猎手专注可见状态 Power（层数 = 跨战斗累计专注，无上限）：
/// - 由 <see cref="Relics.HornetHunterCrest.FocusHits"/> 在战斗开始时同步而来；
/// - 每打出 1 张带【织针】词条的攻击牌 +1 层；
/// - 每层使【织针】攻击与【蓄力斩】伤害 +6%；双倍专注状态下每层 +12%（均无上限）；
/// - 受到任意来源生命伤害（实际掉血 &gt; 0）时专注层数减半（向下取整）。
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

    /// <summary>动态描述：当前专注层数（{Amount}）、每层加成（{FocusBonusPercent}%）与当前倍率（{Multiplier}）。</summary>
    public override LocString Description
    {
        get
        {
            bool high = SilksongModSettings.HighCeilingMode;
            if (!base.IsMutable)
            {
                return new LocString("powers", base.Id.Entry + (high ? ".preview" : ".preview_standard"));
            }

            LocString description = new("powers", base.Id.Entry + (high ? ".description" : ".description_standard"));
            int shownAmount = Math.Min(Amount, HornetHunterFocusRules.FocusCap);
            description.Add("Amount", shownAmount);
            description.Add("FocusBonusPercent", (int)(HornetHunterFocusRules.FocusBonusPerStack * 100m));
            bool doubleFocus = base.Owner?.Player != null
                               && HornetHunterFocusRules.IsDoubleFocusPending(base.Owner.Player);
            description.Add("Multiplier", HornetHunterFocusRules.GetFocusMultiplierText(shownAmount, doubleFocus));
            return description;
        }
    }
}
