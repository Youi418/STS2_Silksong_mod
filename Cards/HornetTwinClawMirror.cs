using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using SilksongMod.Mechanics;
using SilksongMod.Powers;

namespace SilksongMod.Cards;

/// <summary>
/// 仅衍生蓝色工具「双生爪镜」（Claw Mirrors）：稀有，1(0) 费，能力，自身。
/// 仅由【爪镜】<see cref="HornetClawMirror"/> 衍生（升级的【爪镜】衍生的此牌同步升级为 0 费），
/// 绝不进入奖励池、商店、变形池或战斗随机生成（CanBeGeneratedInCombat / CanBeGeneratedByModifiers 均为 false，
/// 且由 <see cref="Pools.HornetCardPool.FilterThroughEpochs"/> 过滤）；
/// 打出后获得 1 层 <see cref="HornetClawMirrorPower"/>（与【爪镜】层数累加）。
/// </summary>
public sealed class HornetTwinClawMirror : HornetBlueToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_twin_claw_mirror";

    public HornetTwinClawMirror()
        : base(1, CardType.Power, CardRarity.Rare, TargetType.Self, AssetEntry)
    {
    }

    public override bool CanBeGeneratedInCombat => false;

    public override bool CanBeGeneratedByModifiers => false;

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HoverTipFactory.FromPower<HornetClawMirrorPower>());

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null)
        {
            return;
        }

        await PowerCmd.Apply<HornetClawMirrorPower>(
            choiceContext,
            base.Owner.Creature,
            1m,
            base.Owner.Creature,
            this);
    }

    protected override void OnUpgrade()
    {
        base.EnergyCost.UpgradeBy(-1);
    }
}
