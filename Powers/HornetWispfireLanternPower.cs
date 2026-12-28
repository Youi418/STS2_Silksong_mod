using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Mechanics;
using SilksongMod.Vfx;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂蓝色工具【灵火提灯】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - <see cref="PowerModel.Amount"/> = 每次触发召唤的【灵火】团数 2(3)（多张叠加累加）；
/// - 玩家回合结束时（<see cref="AfterSideTurnEnd"/>，<c>side == CombatSide.Player</c>）：
///   若当前灵丝 ≥ 1，则消耗 1 点灵丝（<see cref="SilkResource.SpendSilk"/>），
///   依次召唤 Amount 团【灵火】轰击随机存活敌人（确定性 <c>RunState.Rng.CombatTargets.NextItem</c>），
///   每团飞行命中造成 8 点【强制真实伤害】（<see cref="HornetTrueDamageRules.DealForcedTrueDamageAsync"/>）；
/// - 每团播放原版 19 帧灵火飞弹 VFX（<c>wisp_fireball</c>，20 FPS，Additive）与
///   <c>tool_wisp_shoot.ogg</c> / <c>tool_wisp_explode.ogg</c>。
/// </summary>
public sealed class HornetWispfireLanternPower : ModPowerTemplate
{
    /// <summary>每团【灵火】造成的强制真实伤害。</summary>
    public const decimal WispDamage = 8m;

    /// <summary>灵火飞弹默认飞行时长（秒）。</summary>
    private const float WispTravelDuration = 0.42f;

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetWispfireLanternPowerIcon(),
            SilksongAssetPaths.VanillaHornetWispfireLanternPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetWispfireLanternPowerIcon(),
            SilksongAssetPaths.VanillaHornetWispfireLanternPowerIconPlaceholder));

    public override LocString Description =>
        !base.IsMutable || base.Owner == null
            ? new LocString("powers", base.Id.Entry + ".preview")
            : base.Description;

    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player)
        {
            return;
        }

        Creature? owner = base.Owner;
        if (owner == null || owner.IsDead || Amount <= 0)
        {
            return;
        }

        Player? player = owner.Player;
        ICombatState? combatState = owner.CombatState;
        if (player == null || combatState == null)
        {
            return;
        }

        // 灵丝不足 1 时不触发。
        if (SilkResource.GetSilk(player) < 1)
        {
            return;
        }

        if (!CombatManager.Instance.IsInProgress || CombatManager.Instance.IsOverOrEnding)
        {
            return;
        }

        bool spent = await SilkResource.SpendSilk(player, 1, card: null, source: this);
        if (!spent)
        {
            return;
        }

        for (int orb = 0; orb < Amount; orb++)
        {
            if (owner.IsDead || CombatManager.Instance.IsOverOrEnding)
            {
                break;
            }

            List<Creature> enemies = CollectLivingEnemies(owner, combatState);
            if (enemies.Count == 0)
            {
                break;
            }

            Creature? target = player.RunState.Rng.CombatTargets.NextItem(enemies);
            if (target == null || target.IsDead)
            {
                continue;
            }

            Vector2? start = HornetCombatVfx.GetCreatureCenter(owner);
            Vector2? end = HornetCombatVfx.GetCreatureCenter(target);
            float travel = WispTravelDuration;
            if (start.HasValue && end.HasValue)
            {
                travel = HornetCombatVfx.PlayToolWispFireball(start.Value, end.Value, WispTravelDuration);
                if (travel <= 0f)
                {
                    travel = WispTravelDuration;
                }
            }

            HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolWispShootSfx);
            await Cmd.CustomScaledWait(travel * 0.65f, travel);

            if (target.IsDead)
            {
                continue;
            }

            HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolWispExplodeSfx);
            await HornetTrueDamageRules.DealForcedTrueDamageAsync(
                choiceContext,
                target,
                WispDamage,
                owner,
                null);
        }
    }

    private static List<Creature> CollectLivingEnemies(Creature owner, ICombatState combatState)
    {
        List<Creature> enemies = [];
        IReadOnlyList<Creature>? hittable = combatState.HittableEnemies;
        if (hittable == null)
        {
            return enemies;
        }

        for (int i = 0; i < hittable.Count; i++)
        {
            Creature? enemy = hittable[i];
            if (enemy != null && !enemy.IsDead && enemy.Side != owner.Side)
            {
                enemies.Add(enemy);
            }
        }

        return enemies;
    }
}
