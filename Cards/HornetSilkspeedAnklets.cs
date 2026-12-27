using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Mechanics;
using STS2RitsuLib.Combat.SecondaryResources;

namespace SilksongMod.Cards;

/// <summary>
/// 黄色工具「丝速脚环」（Silkspeed Anklets）：普通，1 费 + 1 灵丝，技能，自身。
/// 抽 2(3) 张牌；动态减费（反编译核实 <c>ChoLimbs</c> / <c>Coda</c> 的卡牌自身覆写
/// <see cref="TryModifyEnergyCostInCombat"/> 模式，以及 <c>FeralPower</c> 通过
/// <c>CombatManager.Instance.History.CardPlaysStarted</c> + <c>Resources.EnergyValue == 0</c> 统计 0 费出牌）：
/// 本回合持有者每打出过 1 张 0 费牌或红色工具（<see cref="HornetRedToolCard"/>），
/// 此牌本回合能量费用 -1（1 → 0，最低 0 费）；固定 1 点灵丝消耗不变，灵丝不足 1 时无法打出；
/// <c>HappenedThisTurn</c> 保证下回合自动重置。
/// </summary>
public sealed class HornetSilkspeedAnklets : HornetYellowToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_silkspeed_anklets";
    private const int SilkCost = 1;

    public HornetSilkspeedAnklets()
        : base(1, CardType.Skill, CardRarity.Common, TargetType.Self, AssetEntry)
    {
        this.SecondaryCosts().Set(SilkResource.Id, SilkCost);
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CardsVar(2)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Player? owner = base.Owner;
        if (owner?.Creature == null)
        {
            return;
        }

        await CardPileCmd.Draw(choiceContext, base.DynamicVars.Cards.IntValue, owner);
    }

    /// <summary>本回合费用 -（0 费牌或红色工具的已打出次数），最低 0 费。</summary>
    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        modifiedCost = originalCost;
        if (!base.IsMutable || !ReferenceEquals(card, this) || originalCost <= 0m)
        {
            return false;
        }

        Player? owner = base.Owner;
        ICombatState? combatState = base.CombatState;
        if (owner == null || combatState == null)
        {
            return false;
        }

        int reduction = CountQualifyingPlaysThisTurn(owner, combatState);
        if (reduction <= 0)
        {
            return false;
        }

        decimal newCost = Math.Max(0m, originalCost - reduction);
        if (newCost >= originalCost)
        {
            return false;
        }

        modifiedCost = newCost;
        return true;
    }

    private static int CountQualifyingPlaysThisTurn(Player owner, ICombatState combatState)
    {
        int count = 0;
        foreach (CardPlayStartedEntry entry in CombatManager.Instance.History.CardPlaysStarted)
        {
            if (!entry.HappenedThisTurn(combatState))
            {
                continue;
            }

            CardPlay cardPlay = entry.CardPlay;
            if (cardPlay == null || cardPlay.Player != owner)
            {
                continue;
            }

            if (cardPlay.Card is HornetRedToolCard || cardPlay.Resources.EnergyValue == 0)
            {
                count++;
            }
        }

        return count;
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Cards.UpgradeValueBy(1m);
    }
}
