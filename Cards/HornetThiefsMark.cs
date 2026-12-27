using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using SilksongMod.Mechanics;
using SilksongMod.Powers;

namespace SilksongMod.Cards;

/// <summary>
/// 黄色工具「窃贼印记」（Thief's Mark）：罕见，0 费，技能，自身，无消耗。
/// 本回合内每打出 1 张攻击牌获得 3(5) 金币（全战共享严格 40 金币封顶）；
/// 直到下回合开始前若实际失去生命则扣除 15 金币（至多触发 1 次，最低 0 金）。
/// </summary>
public sealed class HornetThiefsMark : HornetYellowToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_thiefs_mark";
    private const string GoldPerAttackVar = "GoldPerAttack";
    private const string GoldCapVar = "GoldCap";
    private const string PenaltyVar = "Penalty";

    public HornetThiefsMark()
        : base(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self, AssetEntry)
    {
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new IntVar(GoldPerAttackVar, 3m),
        new IntVar(GoldCapVar, HornetThiefsMarkPower.MaxCombatGold),
        new IntVar(PenaltyVar, HornetThiefsMarkPower.PenaltyGold)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null)
        {
            return;
        }

        await HornetThiefsMarkPower.ApplyThiefsMarkAsync(
            choiceContext,
            base.Owner.Creature,
            base.DynamicVars[GoldPerAttackVar].IntValue,
            this);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars[GoldPerAttackVar].UpgradeValueBy(2m);
    }
}
