using System;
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
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Mechanics;
using SilksongMod.Vfx;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂蓝色工具【爪镜】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - <see cref="PowerModel.Amount"/> = 爪镜层数（【爪镜】与【双生爪镜】每次打出各 +1 层）；
/// - 通过统一【缚丝】执行级总线 <see cref="IHornetBindExecutedListener"/>：
///   每段【缚丝】执行时（远航者 3 次 / 多重缚丝器 +1 次），对全体存活敌人造成 <c>5 × Amount</c> 点 <see cref="ValueProp.Unpowered"/> 伤害，
///   并施加 <c>1 × Amount</c> 层<see cref="VulnerablePower"/>；
/// - 触发时播放原版 <c>tool_dazzle_bind.ogg</c> 与第零节重制的 Trobbio 炫光大爆裂 VFX
///   （大黄蜂中心十字爆裂 + 星芒环膨胀 + 竖向强光柱 + 亮片粒子，每名受击敌人中心爆开星芒环并等待 0.16s 后结算伤害）。
/// </summary>
public sealed class HornetClawMirrorPower : ModPowerTemplate, IHornetBindExecutedListener
{
    /// <summary>每层爪镜的缚丝伤害。</summary>
    public const int DamagePerStack = 5;

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetClawMirrorPowerIcon(),
            SilksongAssetPaths.VanillaHornetClawMirrorPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetClawMirrorPowerIcon(),
            SilksongAssetPaths.VanillaHornetClawMirrorPowerIconPlaceholder));

    /// <summary>每次缚丝对全体存活敌人造成的伤害（5 × Amount，规范实例返回 0）。</summary>
    public int BindDamage => base.IsMutable ? DamagePerStack * Math.Max(0, Amount) : 0;

    /// <summary>动态描述：显示每次缚丝伤害（{Damage}）与易伤层数（{Amount}）。</summary>
    public override LocString Description
    {
        get
        {
            if (!base.IsMutable)
            {
                return new LocString("powers", base.Id.Entry + ".preview");
            }

            LocString description = new("powers", base.Id.Entry + ".description");
            description.Add("Damage", BindDamage);
            return description;
        }
    }

    public async Task OnHornetBindExecutedAsync(
        PlayerChoiceContext choiceContext,
        Player owner,
        CardModel? bindCard)
    {
        Creature? self = base.Owner;
        if (self == null || self.IsDead || owner == null || owner.Creature != self || Amount <= 0)
        {
            return;
        }

        ICombatState? combatState = self.CombatState;
        if (combatState == null)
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
                if (enemy != null && !enemy.IsDead && enemy.Side != self.Side)
                {
                    targets.Add(enemy);
                }
            }
        }

        if (targets.Count == 0)
        {
            return;
        }

        // 原版缚丝炫光爆发音效（tool_dazzle_bind.ogg）。
        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolDazzleBindSfx);

        int damage = DamagePerStack * Amount;
        int debuffLayers = Amount;
        bool dualLayer = Amount >= 2;

        // 1) 大黄蜂中心主爆裂：十字交叉 blast + 星芒环扩张 + 竖向强光柱 + 24 颗亮片星屑。
        Vector2? selfCenter = HornetCombatVfx.GetCreatureCenter(self);
        if (selfCenter.HasValue)
        {
            HornetCombatVfx.PlayClawMirrorBurst(selfCenter.Value, dualLayer);
        }

        // 2) 每名受击敌人中心各爆开 1 个 flash_round，让玩家清晰看见炫光炸到全体敌人。
        for (int i = 0; i < targets.Count; i++)
        {
            Vector2? center = HornetCombatVfx.GetCreatureCenter(targets[i]);
            if (center.HasValue)
            {
                HornetCombatVfx.PlayClawMirrorEnemyFlash(center.Value, dualLayer);
            }
        }

        // 3) 等待 0.16s 让炫光先炸开，再结算伤害与易伤。
        await Cmd.CustomScaledWait(0.16f, 0.14f);

        for (int i = 0; i < targets.Count; i++)
        {
            if (self.IsDead || CombatManager.Instance.IsOverOrEnding)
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
                damage,
                ValueProp.Unpowered,
                self,
                null,
                null);

            if (target.IsDead || !target.CanReceivePowers)
            {
                continue;
            }

            await PowerCmd.Apply<VulnerablePower>(choiceContext, target, debuffLayers, self, null);
        }
    }
}
