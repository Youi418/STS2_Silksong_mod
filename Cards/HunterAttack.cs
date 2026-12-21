using MegaCrit.Sts2.Core.Entities.Cards;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using SilksongMod.Mechanics;

namespace SilksongMod.Cards;

/// <summary>
/// 猎手纹章专属普通攻击牌「猎手攻击」：
/// 2 费，【织针攻击】【佩戴】，造成 6 点伤害；
/// 猎手专属：目标敌人相对大黄蜂为正对且实际命中（含被格挡；1/6 空挥不触发）时，
/// 10% 概率触发拼刀（双方互相正对、目标意图为攻击且实际命中；目标本回合失去 1 点力量，同回合可叠加）。
/// </summary>
public sealed class HunterAttack : LittleHornetCrestAttackCard
{
    protected override string AssetEntry => "silksong_mod_card_hunter_attack";

    protected override async Task OnCrestAttackResolvedAsync(
        PlayerChoiceContext choiceContext,
        CardPlay cardPlay,
        int landedHits)
    {
        // 双方互相正对、目标意图为攻击且实际命中时 10% 拼刀；空挥 landedHits = 0 由内部拦截。
        await HunterFocusRules.TryTriggerParryAsync(
            choiceContext,
            base.Owner,
            cardPlay.Target,
            this,
            requireEnemyFacingHornet: true,
            landedHits);
    }
}
