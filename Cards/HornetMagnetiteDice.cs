using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Mechanics;
using SilksongMod.Powers;

namespace SilksongMod.Cards;

/// <summary>
/// 黄色工具「磁石骰」（Magnetite Dice）：稀有，1(0) 费，技能，自身，无消耗。
/// 使用确定性 RNG <c>owner.RunState.Rng.CombatCardSelection.NextInt(1, 7)</c> 掷骰（1～6）：
/// - 1～3：获得 6 点格挡；
/// - 4～5：抽 2 张牌；
/// - 6：获得 2 点能量、抽 3 张牌，并施加 1 层 <see cref="HornetMagnetiteDeflectPower"/>
///   （直到下回合开始前，下次受到敌方攻击伤害时，将待承受生命伤害偏转为 1 点）。
/// 升级仅将费用由 1 费降至 0 费（不添加保留）。
/// </summary>
public sealed class HornetMagnetiteDice : HornetYellowToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_magnetite_dice";
    private const decimal BlockAmount = 6m;
    private const int MinRollInclusive = 1;
    private const int MaxRollExclusive = 7;

    public HornetMagnetiteDice()
        : base(1, CardType.Skill, CardRarity.Rare, TargetType.Self, AssetEntry)
    {
    }

    public override bool GainsBlock => true;

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HoverTipFactory.FromPower<HornetMagnetiteDeflectPower>(),
            HoverTipFactory.Static(StaticHoverTip.Block));

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(BlockAmount, ValueProp.Move)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Player? owner = base.Owner;
        if (owner?.Creature == null)
        {
            return;
        }

        int roll = owner.RunState.Rng.CombatCardSelection.NextInt(MinRollInclusive, MaxRollExclusive);

        if (roll <= 3)
        {
            await CreatureCmd.GainBlock(owner.Creature, BlockAmount, ValueProp.Move, cardPlay);
            return;
        }

        if (roll <= 5)
        {
            await CardPileCmd.Draw(choiceContext, 2m, owner);
            return;
        }

        await PlayerCmd.GainEnergy(2m, owner);
        await CardPileCmd.Draw(choiceContext, 3m, owner);
        await PowerCmd.Apply<HornetMagnetiteDeflectPower>(
            choiceContext,
            owner.Creature,
            1m,
            owner.Creature,
            this);
    }

    protected override void OnUpgrade()
    {
        base.EnergyCost.UpgradeBy(-1);
    }
}
