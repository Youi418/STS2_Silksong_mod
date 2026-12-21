using MegaCrit.Sts2.Core.Entities.Cards;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using SilksongMod.Mechanics;

namespace SilksongMod.Cards;

/// <summary>
/// 猎手纹章专属下劈牌「猎手下劈」：
/// 1 费（递增），【织针攻击】【滞空】【限空】【佩戴】，仅空中可打，造成 6 点伤害；
/// 结算顺序：先造成伤害 → 10% 拼刀（大黄蜂正对目标、目标意图为攻击、含被格挡、空挥不触发，不区分敌人正反面）→ 身位变化 1 → 费用 +1；
/// 猎手专属：2～5 号位实际命中（含被格挡）后，本次滞空期间后续下劈不再触发身位变化；
/// 1/6 号位空挥仍正常身位变化 1 且不锁定；落地时由 AirbornePower 重置 1 费并解除位移锁定。
/// </summary>
public sealed class HunterDive : LittleHornetCrestDiveCard
{
    protected override string AssetEntry => "silksong_mod_card_hunter_dive";

    protected override async Task OnCrestDiveHitResolvedAsync(
        PlayerChoiceContext choiceContext,
        CardPlay cardPlay,
        int landedHits)
    {
        // 大黄蜂正对目标、目标意图为攻击且实际命中（含被格挡，不区分敌人正反面）时 10% 拼刀。
        await HunterFocusRules.TryTriggerParryAsync(
            choiceContext,
            base.Owner,
            cardPlay.Target,
            this,
            requireEnemyFacingHornet: false,
            landedHits);
    }

    protected override bool ShouldChangePositionAfterDive(int landedHits)
    {
        return !LittleHornetRules.IsDiveMovementLocked(base.Owner);
    }

    protected override Task OnCrestDivePositionResolvedAsync(
        PlayerChoiceContext choiceContext,
        CardPlay cardPlay,
        int landedHits)
    {
        // 2～5 号位实际命中敌人（含被格挡）后，本次滞空期间锁定后续下劈位移；1/6 空挥不会进入此处。
        if (landedHits > 0)
        {
            LittleHornetRules.LockDiveMovement(base.Owner);
        }

        return Task.CompletedTask;
    }
}
