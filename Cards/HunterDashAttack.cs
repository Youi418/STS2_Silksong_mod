using MegaCrit.Sts2.Core.Entities.Cards;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using SilksongMod.Mechanics;

namespace SilksongMod.Cards;

/// <summary>
/// 猎手纹章专属冲刺攻击牌「猎手冲刺攻击」（Token，不进随机池）：
/// 2 费，【织针攻击】【佩戴】，造成 6 点伤害；
/// 猎手专属：实际命中敌人（含被格挡）后进入空中状态；1/6 号位空挥不进入空中；
/// 打出后统一变回当前激活纹章的普通攻击牌（猎手纹章即「猎手攻击」）。
/// </summary>
public sealed class HunterDashAttack : LittleHornetCrestDashAttackCard
{
    protected override string AssetEntry => "silksong_mod_card_hunter_dash_attack";

    protected override async Task OnCrestDashAttackResolvedAsync(
        PlayerChoiceContext choiceContext,
        CardPlay cardPlay,
        int landedHits)
    {
        if (landedHits > 0 && base.Owner != null)
        {
            await LittleHornetRules.EnterAirborneAsync(choiceContext, base.Owner, this);
        }
    }
}
