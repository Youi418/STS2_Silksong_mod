using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using SilksongMod.Mechanics;
using SilksongMod.Powers;

using MegaCrit.Sts2.Core.Models.Powers;
namespace SilksongMod.Cards;

/// <summary>
/// 蓝色工具「爪镜」（Claw Mirror）：稀有，1(0) 费，能力，自身。
/// 获得 1 层 <see cref="HornetClawMirrorPower"/>（每次缚丝对全体敌人造成 5 伤害并施加 1 层易伤），
/// 并向手牌加入 1 张衍生卡【双生爪镜】<see cref="HornetTwinClawMirror"/>；
/// 若本牌已升级，衍生的【双生爪镜】同步升级为 0 费。
/// </summary>
public sealed class HornetClawMirror : HornetBlueToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_claw_mirror";

    public HornetClawMirror()
        : base(1, CardType.Power, CardRarity.Rare, TargetType.Self, AssetEntry)
    {
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            HoverTipFactory.FromCard<HornetTwinClawMirror>(base.IsUpgraded),
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HoverTipFactory.FromPower<HornetClawMirrorPower>(),
            HornetHoverTips.Bind(),
            HoverTipFactory.FromPower<VulnerablePower>());

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Player? owner = base.Owner;
        ICombatState? combatState = base.CombatState;
        if (owner?.Creature == null || combatState == null)
        {
            return;
        }

        await PowerCmd.Apply<HornetClawMirrorPower>(
            choiceContext,
            owner.Creature,
            1m,
            owner.Creature,
            this);

        HornetTwinClawMirror twin = combatState.CreateCard<HornetTwinClawMirror>(owner);
        if (base.IsUpgraded)
        {
            twin.UpgradeInternal();
        }

        await CardPileCmd.AddGeneratedCardToCombat(twin, PileType.Hand, owner);
    }

    protected override void OnUpgrade()
    {
        base.EnergyCost.UpgradeBy(-1);
    }
}
