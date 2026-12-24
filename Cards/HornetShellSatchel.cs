using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Mechanics;
using SilksongMod.Powers;

namespace SilksongMod.Cards;

/// <summary>
/// 黄色工具「壳囊」（Shell Satchel）：罕见，2(1) 费，能力，自身。
/// 获得 <see cref="HornetShellSatchelPower"/>：当前所有牌堆（手牌 / 抽牌堆 / 弃牌堆 / 消耗堆 / 打出区）中
/// 全部 <see cref="HornetRedToolCard"/> 的临时弹药上限 +1，并立即对每张调用 <c>ReloadAmmo(1)</c>
/// 使其当前弹药 +1（空匣 0/2 → 1/3，满弹 2/2 → 3/3）；战斗结束后随 Power 移除自动还原。
/// </summary>
public sealed class HornetShellSatchel : HornetYellowToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_shell_satchel";
    private const string PowerVarName = "HornetShellSatchelPower";
    private const int ImmediateAmmoReload = 1;

    private static readonly PileType[] CombatPileOrder =
    [
        PileType.Hand,
        PileType.Draw,
        PileType.Discard,
        PileType.Exhaust,
        PileType.Play,
    ];

    public HornetShellSatchel()
        : base(2, CardType.Power, CardRarity.Uncommon, TargetType.Self, AssetEntry)
    {
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new PowerVar<HornetShellSatchelPower>(1m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Player? owner = base.Owner;
        if (owner?.Creature == null)
        {
            return;
        }

        await PowerCmd.Apply<HornetShellSatchelPower>(
            choiceContext,
            owner.Creature,
            base.DynamicVars[PowerVarName].BaseValue,
            owner.Creature,
            this);

        foreach (PileType pileType in CombatPileOrder)
        {
            CardPile? pile = CardPile.Get(pileType, owner);
            if (pile == null)
            {
                continue;
            }

            foreach (CardModel card in pile.Cards)
            {
                if (card is HornetRedToolCard redTool
                    && redTool.IsMutable
                    && ReferenceEquals(redTool.Owner, owner))
                {
                    redTool.ReloadAmmo(ImmediateAmmoReload);
                }
            }
        }
    }

    protected override void OnUpgrade()
    {
        base.EnergyCost.UpgradeBy(-1);
    }
}
