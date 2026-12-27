using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 通用基底牌「跳蚤旅团小游戏」：罕见，1 费，技能，联机限定；
/// - 通过重写 <c>CardModel.MultiplayerConstraint => CardMultiplayerConstraint.MultiplayerOnly</c> 声明联机限定：
///   <c>CardPoolModel.GetUnlockedCards</c> 在单人运行时过滤掉该牌，<c>CardModel.IsAllowedInRun</c> 亦在单人局拒绝；
/// - 全体存活玩家（确定性顺序 <c>CombatState.Players</c>）各抽 2 张牌并获得 1(2) 点能量。
/// </summary>
public sealed class HornetFleaCaravanMinigame : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_flea_caravan_minigame";

    public HornetFleaCaravanMinigame()
        : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.AllAllies, true)
    {
    }

    public override CardMultiplayerConstraint MultiplayerConstraint => CardMultiplayerConstraint.MultiplayerOnly;

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
    [
        CardKeyword.Exhaust
    ];

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CardsVar(2),
        new EnergyVar(1)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null)
        {
            return;
        }

        ICombatState? combatState = base.CombatState;
        if (combatState == null)
        {
            return;
        }

        decimal drawCount = base.DynamicVars.Cards.BaseValue;
        decimal energyAmount = base.DynamicVars.Energy.BaseValue;

        IReadOnlyList<Player> players = combatState.Players;
        foreach (Player player in players)
        {
            if (player == null || !player.Creature.IsAlive)
            {
                continue;
            }

            await CardPileCmd.Draw(choiceContext, drawCount, player);
            await PlayerCmd.GainEnergy(energyAmount, player);
        }
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Energy.UpgradeValueBy(1m);
    }
}
