using System;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Saves.Runs;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 大黄蜂（Hornet）猎手纹章：
/// - 槽位配置：白 1（开 1/锁 0）、红 2（开 1/锁 1）、蓝 2（开 1/锁 1）、黄 2（开 1/锁 1）；
/// - 贴图零复制复用现有 silksong_mod_relic_hunter_crest.png / _outline.png；
/// - 常驻被动【专注】：每打出 1 张带【织针】词条的攻击牌专注 +1（0～12，跨战斗保留），
///   6～11 层此类牌独立增伤 ×1.3，12 层 ×1.5；缚丝后的下张攻击牌增伤翻倍（×1.6 / ×2.0）；
///   受到任意来源生命伤害（实际掉血 &gt; 0）立即清零；
/// - 绑定专属牌：`[猎手]攻击`（<see cref="HornetHunterAttack"/>）与 `[猎手]缚丝`（<see cref="HornetHunterBind"/>）。
/// </summary>
public sealed class HornetHunterCrest : HornetCrestRelic
{
    private const string AssetFileStem = "silksong_mod_relic_hunter_crest";

    public override RelicRarity Rarity => RelicRarity.Starter;

    public override int WhiteSlotTotal => 1;

    public override int RedSlotTotal => 2;

    public override int BlueSlotTotal => 2;

    public override int YellowSlotTotal => 2;

    public override int DefaultUnlockedWhite => 1;

    public override int DefaultUnlockedRed => 1;

    public override int DefaultUnlockedBlue => 1;

    public override int DefaultUnlockedYellow => 1;

    public override Type AttackCardType => typeof(HornetHunterAttack);

    public override Type BindCardType => typeof(HornetHunterBind);

    /// <summary>猎手纹章对应的「蓄力斩」形态（接入猎手专注乘区与跨纹章切换继承）。</summary>
    public override Type? ChargeAttackCardType => typeof(HornetHunterChargeSlash);

    private int _focusHits;

    /// <summary>[SavedProperty] 猎手跨战斗累计专注命中次数（0～12；跨战斗与读档保留，任意 &gt; 0 生命伤害清零）。</summary>
    [SavedProperty]
    public int FocusHits
    {
        get => _focusHits;
        set => _focusHits = Math.Clamp(value, 0, HornetHunterFocusRules.MaxFocusHits);
    }

    /// <summary>
    /// 贴图零复制复用：直接指向已存在的 silksong_mod_relic_hunter_crest.png 与 _outline.png，
    /// 缺图时通过 ExistsOrPlaceholder 自动回退原版占位。
    /// </summary>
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

    /// <summary>
    /// 猎手【专注】独立乘区增伤（不叠入原版力量等加成）：
    /// 仅当本纹章为当前激活纹章、伤害来源是持有者的【织针】攻击牌（或预留蓄力斩）时生效；
    /// 6～11 层 ×1.3、12 层 ×1.5；本回合处于猎手缚丝双倍专注状态时分别 ×1.6 / ×2.0。
    /// </summary>
    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (base.Owner == null
            || !ReferenceEquals(HornetCrestRules.GetActiveCrest(base.Owner), this)
            || cardSource?.Owner != base.Owner
            || !HornetCrestRules.IsFocusBoostedCard(cardSource))
        {
            return 1m;
        }

        bool doubleFocus = HornetHunterFocusRules.IsDoubleFocusPending(base.Owner);
        return HornetHunterFocusRules.GetFocusMultiplier(FocusHits, doubleFocus);
    }
}
