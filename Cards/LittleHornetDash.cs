using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Mechanics;
using SilksongMod.Powers;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 初始牌「冲刺」：
/// 1 费技能，【滞空】【佩戴】。
/// 空中状态下每次滞空（每次起跳至落地之间）最多只能打出 1 次，打出后本轮滞空期间禁用，落地后重置可用；
/// 身位移动：非空中身位变化 1，空中状态身位变化 2（沿当前朝向逐格移动，含 3↔4 碰撞/绕背与 1/6 边界转向停止）；
/// 非空中状态打出后：将手牌中的「攻击」原地直接替换为「冲刺攻击」（共用 1 个牌位，被替换的「攻击」不留在手牌中）；
/// 若当前处于蓄力禁用态，替换出的「冲刺攻击」随禁用规则一并无法打出；
/// 若下一张打出的牌不是「冲刺攻击」，或回合结束，则立刻还原回「攻击」（由 LittleHornetStarterRelic 的
/// BeforeCardPlayed / BeforeFlush 统一处理）。
/// TODO（阶段 B）：猎手纹章下冲刺攻击的完整效果与绕背位移表现。
/// </summary>
public sealed class LittleHornetDash : LittleHornetInitialCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_little_hornet_dash";

    public LittleHornetDash()
        : base(1, CardType.Skill, CardRarity.Basic, TargetType.Self, true)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<CardKeyword> InitialKeywords =>
    [
        SilkKeywords.StayAirborneKeyword
    ];

    /// <summary>
    /// 空中状态下每次滞空最多只能打出 1 次「冲刺」（由 <see cref="AirbornePower.HasUsedAirDash"/> 记录，
    /// 落地移除空中状态后自动重置可打）；地面无次数限制。
    /// </summary>
    protected override bool IsPlayableInCurrentState()
    {
        if (base.Owner == null)
        {
            return true;
        }

        return !(LittleHornetRules.IsAirborne(base.Owner) && LittleHornetRules.HasUsedAirDash(base.Owner));
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null)
        {
            return;
        }

        // 身位移动：地面变化 1；空中额外 +1（共变化 2），因携带【滞空】不会因此落地。
        if (LittleHornetRules.IsAirborne(base.Owner))
        {
            await LittleHornetSpatialRules.MoveLittleHornetStepsAsync(base.Owner, 2);
            return;
        }

        await LittleHornetSpatialRules.MoveLittleHornetStepsAsync(base.Owner, 1);
        if (base.Owner.Creature == null || base.Owner.Creature.IsDead)
        {
            return;
        }

        // 设计文档：仅非空中状态打出后，才将手牌中的「攻击」替换为「冲刺攻击」。
        ICombatState? combatState = base.CombatState;
        if (combatState == null)
        {
            return;
        }

        CardPile hand = PileType.Hand.GetPile(base.Owner);
        CardModel? attack = hand.Cards.FirstOrDefault(card => card is LittleHornetCrestAttackCard && card.Owner == base.Owner);
        if (attack == null)
        {
            return;
        }

        // 原地替换（保持同一手牌位、同一索引），被替换的攻击牌由 Transform 移出战斗状态。
        // 蓄力期间攻击牌处于禁用态，替换出的冲刺攻击会在自身 IsPlayableInCurrentState 中一并被禁用。
        CardModel? replacement = LittleHornetCrestRules.CreateActiveCrestCard(
            combatState,
            base.Owner,
            LittleHornetCrestCardKind.DashAttack);
        if (replacement == null)
        {
            return;
        }

        await CardCmd.Transform(attack, replacement);
    }
}
