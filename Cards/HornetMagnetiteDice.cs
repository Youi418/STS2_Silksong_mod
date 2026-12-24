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
/// 黄色工具「磁石骰」（Magnetite Dice）：稀有，0 费，技能，自身。
/// 使用确定性 RNG <c>owner.RunState.Rng.CombatCardSelection.NextInt(min, 7)</c>
/// （反编译核实 <c>Rng.NextInt(minInclusive, maxExclusive)</c> 为上闭下开；未升级 min=1 → 1..6，
/// 升级后 min=3 → 3..6）掷骰：
/// - 1～2：获得 6 点格挡并抽 1 张牌；
/// - 3～4：获得 1 点能量并抽 2 张牌；
/// - 5～6：获得 2 点能量、抽 3 张牌，并施加 1 层 <see cref="HornetMagnetiteDeflectPower"/>
///   （本回合下次受到敌方攻击伤害时将待承受生命伤害偏转为 1 点）。
/// </summary>
public sealed class HornetMagnetiteDice : HornetYellowToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_magnetite_dice";
    private const decimal BlockAmount = 6m;
    private const int UnupgradedMinRoll = 1;
    private const int UpgradedMinRoll = 3;
    private const int MaxRollExclusive = 7;

    public HornetMagnetiteDice()
        : base(0, CardType.Skill, CardRarity.Rare, TargetType.Self, AssetEntry)
    {
    }

    public override bool GainsBlock => true;

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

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

        int minRoll = base.IsUpgraded ? UpgradedMinRoll : UnupgradedMinRoll;
        int roll = owner.RunState.Rng.CombatCardSelection.NextInt(minRoll, MaxRollExclusive);

        if (roll <= 2)
        {
            await CreatureCmd.GainBlock(owner.Creature, BlockAmount, ValueProp.Move, cardPlay);
            await CardPileCmd.Draw(choiceContext, 1, owner);
            return;
        }

        if (roll <= 4)
        {
            await PlayerCmd.GainEnergy(1, owner);
            await CardPileCmd.Draw(choiceContext, 2, owner);
            return;
        }

        await PlayerCmd.GainEnergy(2, owner);
        await CardPileCmd.Draw(choiceContext, 3, owner);
        await PowerCmd.Apply<HornetMagnetiteDeflectPower>(
            choiceContext,
            owner.Creature,
            1m,
            owner.Creature,
            this);
    }

    protected override void OnUpgrade()
    {
        // 升级后掷骰下限由出牌时的 IsUpgraded 判定（1..6 → 3..6）。
    }
}
