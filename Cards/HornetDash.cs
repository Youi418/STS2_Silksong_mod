using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 初始牌「冲刺」：
/// 1 费技能，【滞空】【佩戴】。
/// 非空中状态打出后：将手牌中的「攻击」原地直接替换为「冲刺攻击」（共用 1 个手牌位，被替换的「攻击」不留在手牌中）；
/// 若下一张打出的牌不是「冲刺攻击」，或回合结束，则立刻还原回「攻击」（由 HornetStarterRelic 的
/// BeforeCardPlayed / BeforeFlush 统一处理）。
/// TODO（后续阶段）：
/// - 六身位移动：非空中身位变化 1；空中状态下身位变化额外 +1（即变化 2，且因携带【滞空】不落地）；
/// - 猎手纹章下冲刺攻击的完整效果与绕背位移。
/// </summary>
public sealed class HornetDash : HornetInitialCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_dash";

    public HornetDash()
        : base(1, CardType.Skill, CardRarity.Basic, TargetType.Self, true)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<CardKeyword> InitialKeywords =>
    [
        SilkKeywords.StayAirborneKeyword
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        // TODO(六身位): 身位变化 1；若处于空中状态则额外 +1（共变化 2）并保持【滞空】不落地。
        // 设计文档：仅非空中状态打出后，才将手牌中的「攻击」替换为「冲刺攻击」。
        if (HornetRules.IsAirborne(base.Owner))
        {
            return;
        }

        ICombatState? combatState = base.CombatState;
        if (combatState == null)
        {
            return;
        }

        CardPile hand = PileType.Hand.GetPile(base.Owner);
        CardModel? attack = hand.Cards.FirstOrDefault(card => card is HornetAttack && card.Owner == base.Owner);
        if (attack == null)
        {
            return;
        }

        // 原地替换（保持同一手牌位、同一索引），被替换的「攻击」由 Transform 移出战斗状态。
        HornetDashAttack replacement = combatState.CreateCard<HornetDashAttack>(base.Owner);
        await CardCmd.Transform(attack, replacement);
    }
}
