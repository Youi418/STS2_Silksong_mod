using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂蓝色工具【长爪】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - <see cref="PowerModel.Amount"/> = 溅射比例百分比 20(40)（多张叠加累加）；
/// - 每当持有者打出单体【织针】攻击牌（<see cref="HornetCrestRules.IsNeedleAttackCard"/>，
///   明确排除所有【蓄力斩】）对主目标造成伤害后（<see cref="AfterDamageGiven"/>），
///   按 <c>combatState.Enemies</c> 站位索引对主目标左右相邻（idx - 1 / idx + 1）的存活敌人
///   各造成 <c>Math.Round(result.TotalDamage * Amount / 100, AwayFromZero)</c> 点
///   <see cref="ValueProp.Unpowered"/> 溅射伤害；溅射伤害不携带卡牌来源，绝不递归触发长爪。
/// </summary>
public sealed class HornetLongclawPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetLongclawPowerIcon(),
            SilksongAssetPaths.VanillaHornetLongclawPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetLongclawPowerIcon(),
            SilksongAssetPaths.VanillaHornetLongclawPowerIconPlaceholder));

    public override LocString Description =>
        !base.IsMutable || base.Owner == null
            ? new LocString("powers", base.Id.Entry + ".preview")
            : base.Description;

    public override async Task AfterDamageGiven(
        PlayerChoiceContext choiceContext,
        Creature? dealer,
        DamageResult result,
        ValueProp props,
        Creature target,
        CardModel? cardSource)
    {
        // [收割者]攻击 自行完成 40% + 长爪合并溅射，避免【长爪】额外补打第二次溅射。
        if (cardSource is HornetReaperAttack)
        {
            return;
        }

        Creature? owner = base.Owner;
        if (owner == null
            || owner.IsDead
            || Amount <= 0
            || dealer != owner
            || result == null
            || target == null
            || cardSource == null)
        {
            return;
        }

        Player? player = owner.Player;
        if (player == null
            || !cardSource.IsMutable
            || cardSource.Owner != player
            || !HornetCrestRules.IsNeedleAttackCard(cardSource))
        {
            return;
        }

        if (target.Side == owner.Side || result.TotalDamage <= 0)
        {
            return;
        }

        await ApplyAdjacentSplashAsync(
            choiceContext,
            owner,
            target,
            result.TotalDamage,
            Amount);
    }

    /// <summary>
    /// 对主目标左右相邻的存活敌人各造成 1 次 <see cref="ValueProp.Unpowered"/> 溅射伤害
    /// （<c>cardSource: null</c>，不递归触发任何伤害来源联动）。
    /// 供【长爪】自身与 `[收割者]攻击` 的 40% 基础溅射共用。
    /// </summary>
    public static async Task ApplyAdjacentSplashAsync(
        PlayerChoiceContext choiceContext,
        Creature owner,
        Creature primaryTarget,
        int primaryTotalDamage,
        decimal splashPercent)
    {
        if (owner == null
            || owner.IsDead
            || primaryTarget == null
            || primaryTarget.Side == owner.Side
            || primaryTotalDamage <= 0
            || splashPercent <= 0m)
        {
            return;
        }

        decimal splash = Math.Round(
            primaryTotalDamage * splashPercent / 100m,
            MidpointRounding.AwayFromZero);
        if (splash <= 0m)
        {
            return;
        }

        ICombatState? combatState = owner.CombatState;
        IReadOnlyList<Creature>? enemies = combatState?.Enemies;
        if (enemies == null)
        {
            return;
        }

        int index = -1;
        for (int i = 0; i < enemies.Count; i++)
        {
            if (ReferenceEquals(enemies[i], primaryTarget))
            {
                index = i;
                break;
            }
        }

        if (index < 0)
        {
            return;
        }

        Creature? left = index - 1 >= 0 ? enemies[index - 1] : null;
        Creature? right = index + 1 < enemies.Count ? enemies[index + 1] : null;

        await DealSplashAsync(choiceContext, owner, left, splash);

        if (owner.IsDead || CombatManager.Instance.IsOverOrEnding)
        {
            return;
        }

        await DealSplashAsync(choiceContext, owner, right, splash);
    }

    private static async Task DealSplashAsync(
        PlayerChoiceContext choiceContext,
        Creature owner,
        Creature? adjacent,
        decimal splash)
    {
        if (owner.IsDead
            || adjacent == null
            || adjacent.IsDead
            || adjacent.Side == owner.Side)
        {
            return;
        }

        // 不携带 cardSource，避免溅射伤害递归触发长爪。
        await CreatureCmd.Damage(
            choiceContext,
            adjacent,
            splash,
            ValueProp.Unpowered,
            owner,
            null,
            null);
    }
}
