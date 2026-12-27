using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Gold;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂黄色工具【窃贼印记】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - 静态字典 <c>CombatGoldEarnedByPlayer</c> 按 NetId 记录本场战斗通过本牌累计获得的金币（严格 40 封顶），
///   在 <c>WeaverSpindle.BeforeCombatStart/AfterCombatEnd</c> 清理；
/// - 内部 Data 累加本回合每打 1 张攻击获得的金币 <c>GoldPerAttack</c>（3/5，同回合多打可叠加）与扣钱窗口 <c>PenaltyActive</c>；
/// - <see cref="AfterCardPlayed"/>：本回合每打 1 张攻击牌按封顶余额发金币；
/// - <see cref="AfterSideTurnEnd"/>：大黄蜂回合结束清零本回合产金；
/// - <see cref="AfterDamageReceived"/>：实际掉血（UnblockedDamage &gt; 0）时若 <c>PenaltyActive</c> 则至多扣 15 金（最低 0）并关闭窗口；
/// - <see cref="BeforeSideTurnStart"/>（玩家方）：移除整个 Power。
/// </summary>
public sealed class HornetThiefsMarkPower : ModPowerTemplate
{
    public const int MaxCombatGold = 40;
    public const int PenaltyGold = 15;

    private static readonly Dictionary<ulong, int> CombatGoldEarnedByPlayer = new();

    private sealed class Data
    {
        /// <summary>本回合每打出 1 张攻击牌获得的金币（同回合多张累加）。</summary>
        public int GoldPerAttack;

        /// <summary>直到下回合开始前，实际掉血扣钱窗口（每次施加至多触发 1 次）。</summary>
        public bool PenaltyActive;
    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetThiefsMarkPowerIcon(),
            SilksongAssetPaths.VanillaHornetThiefsMarkPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetThiefsMarkPowerIcon(),
            SilksongAssetPaths.VanillaHornetThiefsMarkPowerIconPlaceholder));

    protected override object InitInternalData()
    {
        return new Data();
    }

    private int DisplayGoldPerAttack => base.IsMutable ? GetInternalData<Data>().GoldPerAttack : 0;

    public override LocString Description
    {
        get
        {
            if (!base.IsMutable)
            {
                return new LocString("powers", base.Id.Entry + ".preview");
            }

            LocString description = new("powers", base.Id.Entry + ".description");
            description.Add("GoldPerAttack", DisplayGoldPerAttack);
            description.Add("GoldCap", MaxCombatGold);
            description.Add("PenaltyGold", PenaltyGold);
            return description;
        }
    }

    /// <summary>清理指定玩家（null 时清空全部）的窃贼印记本场累计金币（战斗开始/结束由 WeaverSpindle 调用）。</summary>
    public static void ClearCombatGoldTracking(Player? player)
    {
        if (player == null)
        {
            CombatGoldEarnedByPlayer.Clear();
        }
        else
        {
            CombatGoldEarnedByPlayer.Remove(player.NetId);
        }
    }

    /// <summary>施加/叠加 1 张窃贼印记：累加本回合攻击产金并开启跨敌方回合掉血扣钱窗口。</summary>
    public static async Task ApplyThiefsMarkAsync(
        PlayerChoiceContext choiceContext,
        Creature target,
        int goldPerAttack,
        CardModel? cardSource)
    {
        if (target == null || target.IsDead || goldPerAttack <= 0)
        {
            return;
        }

        HornetThiefsMarkPower? power = await PowerCmd.Apply<HornetThiefsMarkPower>(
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
        data.GoldPerAttack += goldPerAttack;
        data.PenaltyActive = true;
    }

    /// <summary>本回合每打出 1 张攻击牌按全战 40 金封顶余额发金币。</summary>
    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Creature? owner = base.Owner;
        if (owner == null
            || owner.IsDead
            || Amount <= 0
            || owner.Player == null
            || cardPlay?.Card == null
            || cardPlay.Player != owner.Player
            || cardPlay.Card.Type != CardType.Attack)
        {
            return;
        }

        Data data = GetInternalData<Data>();
        if (data.GoldPerAttack <= 0)
        {
            return;
        }

        Player player = owner.Player;
        if (!CombatGoldEarnedByPlayer.TryGetValue(player.NetId, out int earned))
        {
            earned = 0;
        }

        int remaining = Math.Max(0, MaxCombatGold - earned);
        if (remaining <= 0)
        {
            return;
        }

        int grant = Math.Min(remaining, data.GoldPerAttack);
        if (grant <= 0)
        {
            return;
        }

        CombatGoldEarnedByPlayer[player.NetId] = earned + grant;
        Flash();
        await PlayerCmd.GainGold(grant, player);
    }

    /// <summary>大黄蜂回合结束：清零本回合产金，保留掉血扣钱窗口覆盖完整敌方回合。</summary>
    public override Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side == CombatSide.Player && base.IsMutable)
        {
            GetInternalData<Data>().GoldPerAttack = 0;
        }

        return Task.CompletedTask;
    }

    /// <summary>实际失去生命（含【生质护甲】被扣除）时触发至多 1 次扣 15 金（最低 0 金）；被格挡/虚化/缓冲全挡不触发。</summary>
    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        Creature? owner = base.Owner;
        if (owner == null
            || owner.IsDead
            || Amount <= 0
            || !ReferenceEquals(target, owner)
            || result == null
            || !HornetPlasmiumRules.DidLoseHpOrPlasmiumArmor(target, result))
        {
            return;
        }

        Data data = GetInternalData<Data>();
        if (!data.PenaltyActive)
        {
            return;
        }

        data.PenaltyActive = false;
        Player? player = owner.Player;
        if (player == null)
        {
            return;
        }

        int deduct = Math.Min(PenaltyGold, Math.Max(0, player.Gold));
        if (deduct <= 0)
        {
            return;
        }

        Flash();
        await PlayerCmd.LoseGold(deduct, player, GoldLossType.Lost);
    }

    /// <summary>大黄蜂下回合开始时移除整个 Power。</summary>
    public override async Task BeforeSideTurnStart(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Player && base.Owner != null && !base.Owner.IsDead)
        {
            await PowerCmd.Remove(this);
        }
    }
}
