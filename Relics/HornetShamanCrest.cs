using System;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using SilksongMod.Powers;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 萨满纹章（第 2 层「萨满教堂」事件免费获取，<see cref="RelicRarity.Event"/>，不再进入 Boss 随机掉落池）：
/// - 槽位：白 3（开 3/锁 0）｜红 0｜蓝 2（开 0/锁 2）｜黄 0；
/// - 本遗物仅保留槽位/角标/展示；全部战斗被动（【法术共鸣】叠层与伤害乘区）已迁至角色本体级驱动器
///   <see cref="HornetCharacterCombatDriver"/>，即使遗物被 Boss 禁用/融化也照常生效；
/// - 专属牌：`[萨满]攻击`（总计回 2 丝）/ `[萨满]缚丝`（下张灵丝技能免费重放 1 次）/ `[萨满]蓄力斩`。
/// </summary>
public sealed class HornetShamanCrest : HornetCrestRelic
{
    private const string AssetFileStem = "silksong_mod_relic_hornet_shaman_crest";
    private const decimal BaseSilkSkillBonusMultiplier = 0.40m;
    private const decimal ResonanceBonusPerSkill = 0.10m;

    /// <summary>本场战斗已打出的灵丝技能（白卡）张数（由角色驱动器维护）。</summary>
    public int ResonanceStacks => SilksongModSettings.HighCeilingMode
        ? HornetCharacterCombatDriver.GetShamanResonanceStacks(base.IsMutable ? base.Owner : null)
        : 0;

    /// <summary>当前法术共鸣总增伤比例（标准固定 0.40；高上限 0.40 起步、每张白卡 +0.10，无上限）。</summary>
    public decimal CurrentSilkSkillBonusMultiplier => SilksongModSettings.HighCeilingMode
        ? BaseSilkSkillBonusMultiplier + ResonanceBonusPerSkill * Math.Max(0, ResonanceStacks)
        : BaseSilkSkillBonusMultiplier;

    public override RelicRarity Rarity => RelicRarity.Event;

    public override int WhiteSlotTotal => 3;

    public override int RedSlotTotal => 0;

    public override int BlueSlotTotal => 2;

    public override int YellowSlotTotal => 0;

    public override int DefaultUnlockedWhite => 3;

    public override int DefaultUnlockedRed => 0;

    public override int DefaultUnlockedBlue => 0;

    public override int DefaultUnlockedYellow => 0;

    public override Type AttackCardType => typeof(HornetShamanAttack);

    public override Type BindCardType => typeof(HornetShamanBind);

    public override Type? ChargeAttackCardType => typeof(HornetShamanChargeSlash);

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

    public override bool ShowCounter =>
        base.IsMutable
        && CombatManager.Instance.IsInProgress
        && ReferenceEquals(HornetCrestRules.GetActiveCrest(base.Owner), this);

    /// <summary>角标显示当前法术共鸣增伤百分比（如 40 / 50 / 70）。</summary>
    public override int DisplayAmount
    {
        get
        {
            decimal percent = Math.Round(CurrentSilkSkillBonusMultiplier * 100m, MidpointRounding.AwayFromZero);
            return percent >= int.MaxValue ? int.MaxValue : (int)percent;
        }
    }

    public override Task AfterObtained()
    {
        HornetCrestRules.SyncPlayerCrestState(base.Owner);
        return Task.CompletedTask;
    }

    /// <summary>由角色本体驱动器刷新法术共鸣角标显示（仅可变实例）。</summary>
    internal void NotifyResonanceChanged()
    {
        if (base.IsMutable)
        {
            InvokeDisplayAmountChanged();
        }
    }

    /// <summary>
    /// 当前激活的萨满纹章【法术共鸣】总增伤倍率（1 + 当前增伤比例）；非萨满激活时返回 1。
    /// 供【伏特丝】追加雷击伤害按同一百分比加成（不受伏特丝自身 +25% 影响）。
    /// </summary>
    public static decimal GetResonanceDamageMultiplier(Player? player)
    {
        if (!SilksongModSettings.HighCeilingMode)
        {
            return 1m;
        }

        return HornetCrestRules.GetActiveCrest(player) is HornetShamanCrest crest
            ? 1m + crest.CurrentSilkSkillBonusMultiplier
            : 1m;
    }
}
