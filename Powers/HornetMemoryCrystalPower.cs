using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂蓝色工具【记忆晶石】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - <see cref="PowerModel.Amount"/> = 累计延迟总伤（每张记忆晶石施加 12(16)，多张叠加累加）；
/// - <see cref="BeforeSideTurnStart"/> 且 <c>side == CombatSide.Player</c> 时：先安全移除自身，
///   再对全体存活敌人（敌方阵营、未死亡）依次造成累计总伤的 <see cref="ValueProp.Unpowered"/> 伤害。
/// </summary>
public sealed class HornetMemoryCrystalPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetMemoryCrystalPowerIcon(),
            SilksongAssetPaths.VanillaHornetMemoryCrystalPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetMemoryCrystalPowerIcon(),
            SilksongAssetPaths.VanillaHornetMemoryCrystalPowerIconPlaceholder));

    public override async Task BeforeSideTurnStart(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side != CombatSide.Player)
        {
            return;
        }

        Creature? owner = base.Owner;
        if (owner == null)
        {
            return;
        }

        int totalDamage = Amount;
        if (totalDamage <= 0)
        {
            await PowerCmd.Remove(this);
            return;
        }

        // 先移除自身，防止结算伤害过程中重复触发或被再次叠加。
        await PowerCmd.Remove(this);

        if (owner.IsDead || CombatManager.Instance.IsOverOrEnding)
        {
            return;
        }

        List<Creature> targets = [];
        IReadOnlyList<Creature>? hittable = combatState.HittableEnemies;
        if (hittable != null)
        {
            for (int i = 0; i < hittable.Count; i++)
            {
                Creature? enemy = hittable[i];
                if (enemy != null && !enemy.IsDead && enemy.Side != owner.Side)
                {
                    targets.Add(enemy);
                }
            }
        }

        for (int i = 0; i < targets.Count; i++)
        {
            if (CombatManager.Instance.IsOverOrEnding || owner.IsDead)
            {
                break;
            }

            Creature target = targets[i];
            if (target.IsDead)
            {
                continue;
            }

            await CreatureCmd.Damage(
                choiceContext,
                target,
                totalDamage,
                ValueProp.Unpowered,
                owner,
                null,
                null);
        }
    }
}
