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
/// 大黄蜂【征骑号令】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - 内部 Data 记录待下回合开始发放的能量层数与独立增伤百分比（同回合多张叠加累加）；
/// - <see cref="AfterPlayerTurnStart"/>（下回合开始）：发放全部待发能量并激活“首张【织针】攻击或【蓄力斩】”增伤窗口；
///   <see cref="ModifyDamageMultiplicative"/> 对该张牌的全部伤害段（含多段攻击）返回独立乘区倍率（漫游者正常享受）；
/// - <see cref="AfterCardPlayed"/>：该张牌完整结算完毕（<see cref="CardPlay.IsLastInSeries"/>）后关闭窗口并消耗；
/// - 若激活回合结束时仍未打出符合条件的攻击牌，由 <see cref="AfterSideTurnEnd"/> 自动清除。
/// </summary>
public sealed class HornetRallyCallPower : ModPowerTemplate
{
    private sealed class Data
    {
        /// <summary>下回合开始待发放的能量数。</summary>
        public int PendingEnergy;

        /// <summary>下回合开始生效的独立乘区增伤百分比（多张累加）。</summary>
        public decimal PendingBonusPercent;

        /// <summary>当前是否已进入生效回合的“首张牌增伤窗口”。</summary>
        public bool ActiveBuff;

        /// <summary>当前生效回合的独立乘区增伤百分比。</summary>
        public decimal ActiveBonusPercent;
    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetRallyCallPowerIcon(),
            SilksongAssetPaths.VanillaHornetRallyCallPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetRallyCallPowerIcon(),
            SilksongAssetPaths.VanillaHornetRallyCallPowerIconPlaceholder));

    protected override object InitInternalData()
    {
        return new Data();
    }

    /// <summary>战斗内动态描述（待发能量 / 当前增伤百分比）；规范模板预览不显示 0 值，改用 .preview 通用文案。</summary>
    public override LocString Description
    {
        get
        {
            if (!base.IsMutable)
            {
                return new LocString("powers", base.Id.Entry + ".preview");
            }

            Data data = GetInternalData<Data>();
            LocString description = new("powers", base.Id.Entry + ".description");
            description.Add("PendingEnergy", data.ActiveBuff ? 0 : data.PendingEnergy);
            description.Add("BonusPercent", data.ActiveBuff ? data.ActiveBonusPercent : data.PendingBonusPercent);
            return description;
        }
    }

    /// <summary>本牌是否为受【征骑号令】加成并在生效回合首张消耗的牌（【织针】攻击或任意纹章【蓄力斩】）。</summary>
    public static bool IsQualifyingCard(CardModel? card)
    {
        if (card == null || !card.IsMutable)
        {
            return false;
        }

        return (card.Type == CardType.Attack && SilkKeywords.IsHornetNeedle(card))
               || card is HornetCrestChargeSlashCard;
    }

    /// <summary>施加/叠加一张【征骑号令】：记录下回合待发放 1 点能量与本次独立增伤百分比。</summary>
    public static async Task ApplyRallyAsync(
        PlayerChoiceContext choiceContext,
        Creature target,
        decimal bonusPercent,
        CardModel? cardSource)
    {
        if (target == null || target.IsDead)
        {
            return;
        }

        HornetRallyCallPower? power = await PowerCmd.Apply<HornetRallyCallPower>(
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
        data.PendingEnergy += 1;
        data.PendingBonusPercent += System.Math.Max(0m, bonusPercent);
        power.Flash();
    }

    /// <summary>独立乘区：仅对生效回合打出的首张【织针】攻击或【蓄力斩】返回 1 + BonusPercent%。</summary>
    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        Creature? owner = base.Owner;
        Player? player = owner?.Player;
        if (owner == null
            || owner.IsDead
            || player == null
            || !ReferenceEquals(dealer, owner)
            || cardSource == null
            || !cardSource.IsMutable
            || !ReferenceEquals(cardSource.Owner, player)
            || !IsQualifyingCard(cardSource))
        {
            return 1m;
        }

        Data data = GetInternalData<Data>();
        if (!data.ActiveBuff || data.ActiveBonusPercent <= 0m)
        {
            return 1m;
        }

        return 1m + data.ActiveBonusPercent / 100m;
    }

    /// <summary>下回合开始：发放待发能量并激活本回合首张符合条件的攻击牌增伤窗口。</summary>
    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        Creature? owner = base.Owner;
        if (owner == null || owner.IsDead || player == null || !ReferenceEquals(player.Creature, owner))
        {
            return;
        }

        Data data = GetInternalData<Data>();
        int pendingEnergy = data.PendingEnergy;
        decimal pendingPercent = data.PendingBonusPercent;
        data.PendingEnergy = 0;
        data.PendingBonusPercent = 0;

        if (pendingEnergy <= 0 && pendingPercent <= 0m)
        {
            return;
        }

        if (pendingEnergy > 0 && !owner.IsDead)
        {
            await PlayerCmd.GainEnergy(pendingEnergy, player);
        }

        if (!owner.IsDead)
        {
            data.ActiveBuff = pendingPercent > 0m;
            data.ActiveBonusPercent = pendingPercent;
            Flash();
        }
    }

    /// <summary>符合条件的攻击牌完整结算完毕（含多段 / 重放最后一段）后关闭本回合增伤窗口。</summary>
    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Creature? owner = base.Owner;
        if (owner == null
            || owner.IsDead
            || cardPlay?.Card == null
            || cardPlay.Player == null
            || !ReferenceEquals(cardPlay.Player.Creature, owner)
            || !ReferenceEquals(cardPlay.Card.Owner, cardPlay.Player)
            || !cardPlay.IsLastInSeries
            || !IsQualifyingCard(cardPlay.Card))
        {
            return;
        }

        Data data = GetInternalData<Data>();
        if (!data.ActiveBuff)
        {
            return;
        }

        data.ActiveBuff = false;
        data.ActiveBonusPercent = 0m;

        // 本回合未再叠加新的待发号令时立即清除；若已叠加后续号令则保留给下回合发放。
        if (data.PendingEnergy <= 0 && data.PendingBonusPercent <= 0m && Amount > 0)
        {
            await PowerCmd.Remove(this);
        }
    }

    /// <summary>我方回合结束：若增伤窗口已激活但未打出对应攻击牌，则自动清除本 Power。</summary>
    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player)
        {
            return;
        }

        Data data = GetInternalData<Data>();
        if (data.ActiveBuff)
        {
            data.ActiveBuff = false;
            data.ActiveBonusPercent = 0m;
            if (Amount > 0)
            {
                await PowerCmd.Remove(this);
            }
            return;
        }

        if (data.PendingEnergy <= 0 && data.PendingBonusPercent <= 0m && Amount > 0)
        {
            await PowerCmd.Remove(this);
        }
    }
}
