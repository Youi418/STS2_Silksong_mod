using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using SilksongMod.Vfx;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂蓝色工具【锯齿环】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - 层数 = 每次触发对随机存活敌人造成的基础伤害 4(6)（实际伤害再受原版【力量】正负加成，最低 0）；
/// - 每当你打出技能牌，或发动任意【缚丝】时触发；
/// - 因【缚丝】本身是技能牌，打出的 `[纹章]缚丝` 与 `储备缚丝` 在 <see cref="AfterCardPlayed"/> 中均排除
///   （由统一【缚丝】执行级总线 <see cref="IHornetBindExecutedListener"/> 按总执行次数触发），
///   确保每次技能出牌 / 每段缚丝执行各精准触发 1 次，不会重复结算或让储备缚丝多打 1 次；
/// - 以确定性 <c>RunState.Rng.CombatTargets</c> 选择随机存活敌人，造成 <see cref="ValueProp.Unpowered"/> 伤害
///   （已手动计入力量，避免与 <see cref="StrengthPower"/> 重复加成）并在目标处播放原版 <c>sawtooth_slash</c>（8 帧 @24 FPS）
///   + <c>tool_cogwork_saw.ogg</c>。
/// </summary>
public sealed class HornetSawtoothCircletPower : ModPowerTemplate, IHornetBindExecutedListener
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetSawtoothCircletPowerIcon(),
            SilksongAssetPaths.VanillaHornetSawtoothCircletPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetSawtoothCircletPowerIcon(),
            SilksongAssetPaths.VanillaHornetSawtoothCircletPowerIconPlaceholder));

    public override LocString Description
    {
        get
        {
            bool high = SilksongModSettings.HighCeilingMode;
            if (!base.IsMutable || base.Owner == null)
            {
                return new LocString("powers", base.Id.Entry + (high ? ".preview" : ".preview_standard"));
            }

            LocString description = new("powers", base.Id.Entry + (high ? ".description" : ".description_standard"));
            description.Add("Amount", Amount);
            return description;
        }
    }

    /// <summary>打出技能牌时触发；缚丝牌交由统一缚丝总线处理，避免同一张缚丝触发两次。</summary>
    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null
            || base.Owner.IsDead
            || Amount <= 0
            || cardPlay?.Card == null
            || cardPlay.Card.Type != CardType.Skill
            || cardPlay.Card is HornetCrestBindCard
            || cardPlay.Card is HornetReserveBind
            || cardPlay.Player == null
            || cardPlay.Player != base.Owner.Player)
        {
            return;
        }

        await TriggerRandomEnemyHitAsync(choiceContext);
    }

    /// <summary>单段【缚丝】执行完毕后触发一次（执行级，远航者 3 次 / 多重缚丝器 +1 次）。</summary>
    public async Task OnHornetBindExecutedAsync(
        PlayerChoiceContext choiceContext,
        Player owner,
        CardModel? bindCard)
    {
        if (base.Owner == null
            || base.Owner.IsDead
            || Amount <= 0
            || owner == null
            || owner.Creature != base.Owner)
        {
            return;
        }

        await TriggerRandomEnemyHitAsync(choiceContext);
    }

    private async Task TriggerRandomEnemyHitAsync(PlayerChoiceContext choiceContext)
    {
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

        List<Creature> enemies = [];
        IReadOnlyList<Creature>? hittable = combatState.HittableEnemies;
        if (hittable != null)
        {
            for (int i = 0; i < hittable.Count; i++)
            {
                Creature? enemy = hittable[i];
                if (enemy != null && !enemy.IsDead)
                {
                    enemies.Add(enemy);
                }
            }
        }

        if (enemies.Count == 0)
        {
            return;
        }

        Creature? target = player.RunState.Rng.CombatTargets.NextItem(enemies);
        if (target == null || target.IsDead)
        {
            return;
        }

        int damage = Amount;
        if (SilksongModSettings.HighCeilingMode)
        {
            int strength = owner.GetPower<StrengthPower>()?.Amount ?? 0;
            damage = Math.Max(0, Amount + strength);
        }

        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolCogworkSawSfx);
        Vector2? center = HornetCombatVfx.GetCreatureCenter(target);
        if (center.HasValue)
        {
            HornetCombatVfx.PlaySawtoothSlash(center.Value);
        }

        await CreatureCmd.Damage(
            choiceContext,
            target,
            damage,
            ValueProp.Unpowered,
            owner,
            null,
            null);
    }
}
