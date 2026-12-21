using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 拼刀临时力量下降（Debuff，可叠加）：
/// - 施加时立即对目标敌人施加等量负向 <see cref="StrengthPower"/>（-Amount）；
/// - 同回合多次触发拼刀时按新增层数继续降低力量（叠加）；
/// - 目标所在敌方回合结束时移除本状态并恢复等量力量（仅本回合内有效）。
/// 图标：优先模组 ui/combat/powers/hunter_parry_strength_down_power.png，缺失时回退原版 strength_power.png 占位。
/// </summary>
public sealed class HunterParryStrengthDownPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Debuff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HunterParryStrengthDownPowerIcon(),
            SilksongAssetPaths.VanillaHunterParryStrengthDownPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HunterParryStrengthDownPowerIcon(),
            SilksongAssetPaths.VanillaHunterParryStrengthDownPowerIconPlaceholder));

    /// <summary>首次施加：立即降低等量力量。</summary>
    public override async Task BeforeApplied(Creature target, decimal amount, Creature? applier, CardModel? cardSource)
    {
        await PowerCmd.Apply<StrengthPower>(
            new ThrowingPlayerChoiceContext(),
            target,
            -amount,
            applier,
            cardSource,
            silent: true);
    }

    /// <summary>同回合叠加：每次新增层数继续降低等量力量（首次施加不重复扣减）。</summary>
    public override async Task AfterPowerAmountChanged(
        PlayerChoiceContext choiceContext,
        PowerModel power,
        decimal amount,
        Creature? applier,
        CardModel? cardSource)
    {
        if (power == this && amount != (decimal)base.Amount)
        {
            await PowerCmd.Apply<StrengthPower>(
                choiceContext,
                base.Owner,
                -amount,
                applier,
                cardSource,
                silent: true);
        }
    }

    /// <summary>目标所在阵营回合结束时移除本状态并恢复等量力量。</summary>
    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (participants == null || !ContainsOwner(participants))
        {
            return;
        }

        int restoreAmount = base.Amount;
        await PowerCmd.Remove(this);
        await PowerCmd.Apply<StrengthPower>(
            choiceContext,
            base.Owner,
            restoreAmount,
            base.Owner,
            null,
            silent: true);
    }

    private bool ContainsOwner(IEnumerable<Creature> participants)
    {
        foreach (Creature participant in participants)
        {
            if (participant == base.Owner)
            {
                return true;
            }
        }

        return false;
    }
}
