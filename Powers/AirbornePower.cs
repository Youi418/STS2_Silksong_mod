using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 空中状态（专属状态 Power，非叠层：<see cref="PowerStackType.Single"/>）：
/// - 进入：跳跃、猎手纹章【冲刺攻击】等；重复进入不叠加层数，仅维持状态存在；
/// - 空中减伤：受到的攻击伤害 ×0.5（<see cref="ModifyDamageMultiplicative"/>）；
/// - 空中免疫荆棘反伤：由 Patches/HornetAirbornePatches.cs 在 ThornsPower.BeforeDamageReceived 层拦截；
/// - 空中仅禁用「跳跃」；「冲刺」每次滞空最多打出 1 次（由 <see cref="HasUsedAirDash"/> 记录，落地自动重置）；解锁【限空】牌；
///   各卡牌可打出性由其自身 IsPlayableInCurrentState 判定；
/// - 空中抽牌优先【限空】（由 Patches/HornetAirbornePatches.cs 拦截 CardPileCmd.DrawInternal）；
/// - 落地：在空中打出不带【滞空】且非空中来源牌的牌后立即落地；回合结束时若未落地，则在怪物行动前自动落地
///   （披风类延长效果 TODO：见 HornetRules.CanExtendAirborneThroughTurnEnd）；
/// - 落地清理：移除时重置「下劈」费用递增回 1 费，并留好六身位锁定重置的 TODO。
/// 图标：优先模组 ui/combat/powers/airborne_power.png，缺失时回退原版 soar_power.png 占位。
/// </summary>
public sealed class AirbornePower : ModPowerTemplate
{
    private sealed class Data
    {
        /// <summary>记录每次出牌开始前该玩家是否已处于空中（仅记录本 Power 已存在时发生的出牌）。</summary>
        public Dictionary<CardPlay, bool> AirborneAtPlayStart { get; } = new();

        /// <summary>本次滞空期间是否已打出过空中「冲刺」（地面冲刺不计入；落地移除本 Power 后自动重置）。</summary>
        public bool HasUsedAirDash;
    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Single;

    /// <summary>本次滞空期间是否已使用空中「冲刺」（默认 false，落地清除状态后自动重置）。</summary>
    public bool HasUsedAirDash
    {
        get => GetInternalData<Data>().HasUsedAirDash;
        private set => GetInternalData<Data>().HasUsedAirDash = value;
    }

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.AirbornePowerIcon(),
            SilksongAssetPaths.VanillaAirbornePowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.AirbornePowerIcon(),
            SilksongAssetPaths.VanillaAirbornePowerIconPlaceholder));

    protected override object InitInternalData()
    {
        return new Data();
    }

    /// <summary>空中减伤：受到的攻击伤害减半（仅对己方受击且属于攻击伤害生效）。</summary>
    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (target != base.Owner || !props.IsPoweredAttack())
        {
            return 1m;
        }

        return HornetRules.AirborneDamageMultiplier;
    }

    /// <summary>进入空中时确保下劈费用为基准 1 费，并重置本次滞空的空中冲刺计数。</summary>
    public override Task AfterApplied(Creature? applier, CardModel? cardSource)
    {
        HasUsedAirDash = false;
        HornetRules.ResetDiveCosts(base.Owner.Player);
        return Task.CompletedTask;
    }

    /// <summary>落地清理：移除空中状态（任意原因）时重置下劈费用递增与空中冲刺计数。</summary>
    public override Task AfterRemoved(Creature oldOwner)
    {
        GetInternalData<Data>().HasUsedAirDash = false;
        GetInternalData<Data>().AirborneAtPlayStart.Clear();
        HornetRules.ResetDiveCosts(oldOwner.Player);
        return Task.CompletedTask;
    }

    /// <summary>出牌前记录：若此时已处于空中，则本次出牌按「空中出牌」判定落地规则。</summary>
    public override Task BeforeCardPlayed(CardPlay cardPlay)
    {
        if (cardPlay.Player == base.Owner.Player)
        {
            Data data = GetInternalData<Data>();
            data.AirborneAtPlayStart[cardPlay] = true;
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// 空中落地规则：在空中状态打出任何不带【滞空】词条的牌后立即落地；
    /// 若本次出牌前不在空中（例如刚由本牌进入空中），或该牌本身是进入空中的来源牌（如冲刺攻击），则不落地。
    /// </summary>
    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Player != base.Owner.Player)
        {
            return;
        }

        Data data = GetInternalData<Data>();
        bool wasAirborne = data.AirborneAtPlayStart.Remove(cardPlay, out bool recorded) && recorded;
        if (!wasAirborne)
        {
            return;
        }

        CardModel card = cardPlay.Card;

        // 仅在空中状态打出「冲刺」时计为已使用空中冲刺（地面冲刺不计入）。
        if (card is HornetDash)
        {
            HasUsedAirDash = true;
        }

        if (SilkKeywords.HasStayAirborne(card))
        {
            return;
        }

        if (card is IHornetAirborneSource)
        {
            return;
        }

        Flash();
        await PowerCmd.Remove(this);
    }

    /// <summary>
    /// 回合结束自动落地：玩家回合结束时（怪物行动前），若仍处于空中且无披风类延长效果，则自动落地。
    /// </summary>
    public override async Task BeforeSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || participants == null || !ContainsOwner(participants))
        {
            return;
        }

        if (HornetRules.CanExtendAirborneThroughTurnEnd(base.Owner.Player))
        {
            return;
        }

        Flash();
        await PowerCmd.Remove(this);
    }

    private bool ContainsOwner(IEnumerable<Creature> participants)
    {
        foreach (Creature participant in participants)
        {
            if (participant == base.Owner)
            {
                return true;
            }
        }

        return false;
    }
}
