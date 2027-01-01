using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using SilksongMod.Mechanics;
using SilksongMod.Powers;

namespace SilksongMod.Cards;

/// <summary>
/// 蓝色工具「灵火提灯」（Wispfire Lantern）：稀有，2(1) 费，能力，自身。
/// 获得 <see cref="HornetWispfireLanternPower"/>：玩家回合结束时，若当前灵丝 ≥ 1，
/// 消耗 1 点灵丝并召唤 2(3) 团【灵火】轰击随机存活敌人，每团造成 8 点【强制真实伤害】；
/// 每次成功触发后，本场战斗单团【灵火】伤害永久 +1（8 → 9 → 10…）。
/// </summary>
public sealed class HornetWispfireLantern : HornetBlueToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_wispfire_lantern";
    private const string PowerVarName = "HornetWispfireLanternPower";

    public HornetWispfireLantern()
        : base(2, CardType.Power, CardRarity.Rare, TargetType.Self, AssetEntry)
    {
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HornetHoverTips.Wispfire(),
            HoverTipFactory.FromKeyword(SilkKeywords.ForcedTrueDamageKeyword));

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new PowerVar<HornetWispfireLanternPower>(2m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null)
        {
            return;
        }

        await PowerCmd.Apply<HornetWispfireLanternPower>(
            choiceContext,
            base.Owner.Creature,
            base.DynamicVars[PowerVarName].BaseValue,
            base.Owner.Creature,
            this);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars[PowerVarName].UpgradeValueBy(1m);
    }
}
