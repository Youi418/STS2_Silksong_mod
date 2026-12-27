using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Mechanics;

namespace SilksongMod.Cards;

/// <summary>
/// 蓝色工具「撬赃钩」（Snitch Pick）：稀有，2 费，攻击，单体，<b>无【织针】标签</b>。
/// 对单个敌人造成 11(15) 点伤害 2 次；若击杀非爪牙敌人，获得 25(35) 金币与 4(6) 点灵丝（仅触发 1 次）。
/// 仍继承 <see cref="HornetBlueToolCard"/>，织入蓝槽后获得【保留】。
/// </summary>
public sealed class HornetSnitchPick : HornetBlueToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_snitch_pick";
    private const int HitCount = 2;

    public HornetSnitchPick()
        : base(2, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy, AssetEntry)
    {
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(11m, ValueProp.Move),
        new RepeatVar(HitCount),
        new IntVar("Gold", 25m),
        new IntVar("Silk", 4m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var owner = base.Owner;
        Creature? target = cardPlay.Target;
        if (owner?.Creature == null || target == null)
        {
            return;
        }

        bool isNonMinion = !target.HasPower<MinionPower>();

        await HornetCrestAttackCard.ExecuteHunterAttackAsync(
            this,
            choiceContext,
            cardPlay,
            base.DynamicVars.Damage.BaseValue,
            hitCount: HitCount);

        if (!isNonMinion || !target.IsDead || owner.Creature.IsDead)
        {
            return;
        }

        int gold = base.DynamicVars["Gold"].IntValue;
        int silk = base.DynamicVars["Silk"].IntValue;
        if (gold > 0)
        {
            await PlayerCmd.GainGold(gold, owner);
        }

        if (silk > 0)
        {
            await SilkResource.GainSilk(owner, silk, this);
        }
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Damage.UpgradeValueBy(4m);
        base.DynamicVars["Gold"].UpgradeValueBy(10m);
        base.DynamicVars["Silk"].UpgradeValueBy(2m);
    }
}
