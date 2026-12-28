using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂【野兽缚丝】状态（Buff / Single），持续到本回合结束且不因吸血次数耗尽而提前移除：
/// 1. 吸血：本回合每次打出攻击牌后，回复 <c>HealPerHit</c>（3/4）点生命，单次缚丝至多触发 3 次（剩余次数存于内部 Data，
///    不计入缚丝回血配额，且耗尽后增伤仍保持到回合结束）；
/// 2. 增伤：<see cref="ModifyDamageMultiplicative"/> 对持有者的【织针】攻击牌与任意纹章【蓄力斩】返回 ×1.25；
/// 3. 对格挡双倍伤害：引擎 <c>Creature.DamageBlockInternal</c> 无独立“破盾伤害”钩子，
///    在 <see cref="ModifyDamageMultiplicative"/> 中当 <c>target != null &amp;&amp; target.Block &gt; 0</c> 时再 ×2（卡面预览一致）；
/// 4. 我方回合结束时由 <see cref="AfterSideTurnEnd"/> 自动移除。
/// </summary>
public sealed class HornetBeastBindPower : ModPowerTemplate
{
    private const int DefaultHealCount = 3;
    private const decimal DefaultHealPerHit = 3m;
    private const decimal DamageMultiplier = 1.25m;
    private const decimal BlockedTargetMultiplier = 2m;

    private sealed class Data
    {
        public int RemainingHeals = DefaultHealCount;

        public decimal HealPerHit = DefaultHealPerHit;
    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Single;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetBeastBindPowerIcon(),
            SilksongAssetPaths.VanillaHornetBeastBindPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetBeastBindPowerIcon(),
            SilksongAssetPaths.VanillaHornetBeastBindPowerIconPlaceholder));

    protected override object InitInternalData()
    {
        return new Data();
    }

    /// <summary>动态描述：显示每次吸血量（{HealPerHit}）与剩余次数（{RemainingHeals}）。</summary>
    public override LocString Description
    {
        get
        {
            if (!base.IsMutable || base.Owner == null)
            {
                return new LocString("powers", base.Id.Entry + ".preview");
            }

            LocString description = new("powers", base.Id.Entry + ".description");
            Data? data = base.IsMutable ? GetInternalData<Data>() : null;
            description.Add("HealPerHit", (int)(data?.HealPerHit ?? DefaultHealPerHit));
            description.Add("RemainingHeals", data?.RemainingHeals ?? DefaultHealCount);
            return description;
        }
    }

    /// <summary>施加/刷新野兽缚丝：吸血次数重置为 3，单次吸血量按卡牌是否升级取 3 或 4。</summary>
    public static async Task ApplyBeastBindAsync(
        PlayerChoiceContext choiceContext,
        Creature target,
        int healPerHit,
        CardModel? cardSource)
    {
        if (target == null)
        {
            return;
        }

        HornetBeastBindPower? power = await PowerCmd.Apply<HornetBeastBindPower>(
            choiceContext,
            target,
            1m,
            target,
            cardSource);
        if (power == null)
        {
            return;
        }

        Data data = power.GetInternalData<Data>();
        data.RemainingHeals = DefaultHealCount;
        data.HealPerHit = Math.Clamp(healPerHit, 1, 99);
    }

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (base.Owner == null || cardSource == null)
        {
            return 1m;
        }

        Player? player = base.Owner.Player;
        if (player == null || cardSource.Owner != player)
        {
            return 1m;
        }

        bool isNeedleAttack = cardSource.Type == CardType.Attack && SilkKeywords.IsHornetNeedle(cardSource);
        bool isChargeSlash = cardSource is HornetCrestChargeSlashCard;
        if (!isNeedleAttack && !isChargeSlash)
        {
            return 1m;
        }

        decimal multiplier = DamageMultiplier;
        if (target != null && target.Block > 0)
        {
            multiplier *= BlockedTargetMultiplier;
        }

        return multiplier;
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null || cardPlay == null || base.Owner.IsDead)
        {
            return;
        }

        Player? player = base.Owner.Player;
        if (player == null || cardPlay.Player != player)
        {
            return;
        }

        CardModel? card = cardPlay.Card;
        if (card == null || card.Type != CardType.Attack)
        {
            return;
        }

        Data data = GetInternalData<Data>();
        if (data.RemainingHeals <= 0 || data.HealPerHit <= 0m)
        {
            return;
        }

        data.RemainingHeals--;
        await CreatureCmd.Heal(base.Owner, data.HealPerHit);
    }

    /// <summary>我方回合结束时自动移除本 Power。</summary>
    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side == CombatSide.Player)
        {
            await PowerCmd.Remove(this);
        }
    }
}
