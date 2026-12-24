using System;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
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
/// - 常驻被动（仅本纹章激活时生效）：所有白卡「灵丝技能」（<see cref="HornetCrestRules.IsSilkSkillCard"/>）伤害 +40%，
///   在 <see cref="ModifyDamageMultiplicative"/> 返回 1.4m；明确排除普通【织针】攻击与【蓄力斩】；
/// - 专属牌：`[萨满]攻击`（总计回 2 丝）/ `[萨满]缚丝`（下张灵丝技能免费重放 1 次）/ `[萨满]蓄力斩`。
/// </summary>
public sealed class HornetShamanCrest : HornetCrestRelic
{
    private const string AssetFileStem = "silksong_mod_relic_hornet_shaman_crest";
    private const decimal SilkSkillDamageMultiplier = 1.4m;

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

    public override Task AfterObtained()
    {
        HornetCrestRules.SyncPlayerCrestState(base.Owner);
        return Task.CompletedTask;
    }

    /// <summary>
    /// 常驻被动：萨满纹章激活时，灵丝技能（白卡）伤害 ×1.4。
    /// 若持有者同时持有【伏特丝】（+25%），在统一加法倍率入口合并为 1.40 + 0.25 = 1.65，
    /// 由本纹章独占返回，<see cref="HornetVoltFilamentPower"/> 自身在萨满激活时返回 1，避免乘算成 1.75。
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
            || cardSource == null
            || !cardSource.IsMutable
            || cardSource.Owner != base.Owner
            || !ReferenceEquals(HornetCrestRules.GetActiveCrest(base.Owner), this)
            || !HornetCrestRules.IsSilkSkillCard(cardSource))
        {
            return 1m;
        }

        decimal multiplier = SilkSkillDamageMultiplier;
        if (base.Owner.Creature != null && base.Owner.Creature.GetPower<HornetVoltFilamentPower>() != null)
        {
            multiplier += HornetVoltFilamentPower.DamageBonusMultiplier;
        }

        return multiplier;
    }
}
