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
/// 大黄蜂【野兽缚丝】状态（Buff / Single），持续到本回合结束：
/// 1. 吸血：本回合每次打出攻击牌后，回复 <c>HealPerHit</c>（3/4）点生命，**不限次数**（不计入缚丝回血配额，仅攻击牌触发）；
/// 1.5 血债血偿：状态生效期间，任意类型卡牌能量不足时可用生命代替能量打出（每缺 1 点能量扣 3 点生命）；
/// 2. 增伤：<see cref="ModifyDamageMultiplicative"/> 对持有者的【织针】攻击牌与任意纹章【蓄力斩】返回 ×1.25；
/// 3. 对格挡双倍伤害：引擎 <c>Creature.DamageBlockInternal</c> 无独立“破盾伤害”钩子，
///    在 <see cref="ModifyDamageMultiplicative"/> 中当 <c>target != null &amp;&amp; target.Block &gt; 0</c> 时再 ×2（卡面预览一致）；
/// 4. 我方回合结束时由 <see cref="AfterSideTurnEnd"/> 自动移除。
/// </summary>
public sealed class HornetBeastBindPower : ModPowerTemplate
{
    private const int StandardMaxHealsPerTurn = 3;
    private const decimal DefaultHealPerHit = 3m;
    private const decimal DamageMultiplier = 1.25m;
    private const decimal BlockedTargetMultiplier = 2m;

    private sealed class Data
    {
        public decimal HealPerHit = DefaultHealPerHit;

        /// <summary>标准模式：本回合剩余可触发吸血次数（至多 3 次）；高上限模式不消耗。</summary>
        public int RemainingHeals = StandardMaxHealsPerTurn;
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

    /// <summary>动态描述：显示每次吸血量（{HealPerHit}）。</summary>
    public override LocString Description
    {
        get
        {
            bool high = SilksongModSettings.HighCeilingMode;
            if (!base.IsMutable || base.Owner == null)
            {
                return new LocString("powers", base.Id.Entry + (high ? ".preview" : ".preview_standard"));
            }

            LocString description = new("powers", base.Id.Entry + (high ? ".description" : ".description_standard"));
            Data? data = base.IsMutable ? GetInternalData<Data>() : null;
            description.Add("HealPerHit", (int)(data?.HealPerHit ?? DefaultHealPerHit));
            return description;
        }
    }

    /// <summary>施加/刷新野兽缚丝：单次吸血量按卡牌是否升级取 3 或 4。</summary>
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
        data.HealPerHit = Math.Clamp(healPerHit, 1, 99);
        data.RemainingHeals = StandardMaxHealsPerTurn;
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
        if (data.HealPerHit <= 0m)
        {
            return;
        }

        if (!SilksongModSettings.HighCeilingMode)
        {
            if (data.RemainingHeals <= 0)
            {
                return;
            }

            data.RemainingHeals--;
        }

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
