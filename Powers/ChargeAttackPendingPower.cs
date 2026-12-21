using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 【蓄力攻击】延后结算挂起状态：
/// - 打出「蓄力攻击」当回合不造成伤害、不回丝，仅记录目标并挂起；
/// - 下个己方回合开始时（AfterPlayerTurnStart）结算：目标仍存活则造成延后伤害，目标已死亡则安全跳过；
/// - 默认猎手纹章：造成 2 段伤害（每段为当前「攻击」牌伤害的 1.4 倍），每段实际命中触发 1 次【织针攻击】
///   回 1 灵丝（共 2 点）；其他纹章暂按单段 1 倍回退（TODO）。
/// - 结算完毕后移除本状态，确保不会在打出回合或后续回合重复结算/重复回丝。
/// 图标：优先模组 ui/combat/powers/charge_attack_pending_power.png，缺失时回退原版 burst_power.png 占位。
/// </summary>
public sealed class ChargeAttackPendingPower : ModPowerTemplate
{
    private sealed class PendingCharge
    {
        public uint? TargetCombatId;
    }

    private sealed class Data
    {
        public List<PendingCharge> Charges { get; } = [];
    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Single;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.ChargeAttackPendingPowerIcon(),
            SilksongAssetPaths.VanillaChargeAttackPendingPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.ChargeAttackPendingPowerIcon(),
            SilksongAssetPaths.VanillaChargeAttackPendingPowerIconPlaceholder));

    protected override object InitInternalData()
    {
        return new Data();
    }

    /// <summary>挂起一次蓄力攻击（记录目标生物在战斗中的 CombatId；目标为空时以 null 记录并安全跳过）。</summary>
    public void AddPendingCharge(uint? targetCombatId)
    {
        GetInternalData<Data>().Charges.Add(new PendingCharge { TargetCombatId = targetCombatId });
    }

    /// <summary>下个己方回合开始时结算全部挂起的蓄力攻击，然后移除本状态。</summary>
    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player == null || player != base.Owner.Player)
        {
            return;
        }

        Data data = GetInternalData<Data>();
        if (data.Charges.Count == 0)
        {
            await PowerCmd.Remove(this);
            return;
        }

        List<PendingCharge> charges = data.Charges.ToList();
        data.Charges.Clear();

        if (CombatManager.Instance.IsOverOrEnding || base.Owner.IsDead)
        {
            await PowerCmd.Remove(this);
            return;
        }

        ICombatState? combatState = base.Owner.CombatState;
        PlayerCombatState? playerCombatState = player.PlayerCombatState;
        if (combatState == null || playerCombatState == null)
        {
            await PowerCmd.Remove(this);
            return;
        }

        CardModel? sourceCard = playerCombatState.AllCards.OfType<HornetChargeAttack>().FirstOrDefault();
        if (sourceCard == null)
        {
            Log.Warn("[SilksongMod] 蓄力攻击延后结算时未找到「蓄力攻击」牌实例，已安全跳过本次伤害。");
            await PowerCmd.Remove(this);
            return;
        }

        bool hunterCrest = HornetRules.IsHunterCrestActive(player);
        int hitsPerCharge = hunterCrest ? HornetRules.HunterChargeHits : 1;
        decimal multiplier = hunterCrest ? HornetRules.HunterChargeMultiplier : 1m;

        foreach (PendingCharge charge in charges)
        {
            if (base.Owner.IsDead || CombatManager.Instance.IsOverOrEnding)
            {
                break;
            }

            Creature? target = combatState.GetCreature(charge.TargetCombatId);
            if (target == null || target.IsDead)
            {
                // 目标已死亡：安全跳过该次蓄力，不报错也不回丝。
                continue;
            }

            decimal perHitDamage = HornetRules.GetCurrentAttackDamage(player) * multiplier;
            if (perHitDamage <= 0m)
            {
                continue;
            }

            Flash();
            AttackCommand attackCommand = DamageCmd.Attack(perHitDamage)
                .WithHitCount(hitsPerCharge)
                .FromCard(sourceCard, null)
                .Targeting(target)
                .WithHitFx("vfx/vfx_attack_slash");
            await attackCommand.Execute(choiceContext);

            // 每段实际结算的命中触发 1 次【织针攻击】回 1 丝；目标提前死亡导致的未命中段不回丝。
            int landedHits = attackCommand.Results.Count();
            for (int i = 0; i < landedHits; i++)
            {
                await SilkResource.GainSilk(player, SilkResource.NeedleAttackSilkGain, sourceCard);
            }
        }

        await PowerCmd.Remove(this);
    }
}
