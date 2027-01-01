using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Mechanics;
using SilksongMod.Relics;
using SilksongMod.Vfx;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂蓝色工具【伏特丝】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Single"/>）：
/// - 所有白色【灵丝技能】伤害 +25%；与萨满纹章【法术共鸣】在统一加法倍率入口合并
///   （由 <see cref="HornetShamanCrest"/> 负责加法合计，本 Power 在萨满纹章激活时不再重复乘算）；
/// - 【灵丝技能】触发追加固定次数 5 点伤害（<see cref="ValueProp.Unpowered"/>，同步乘以萨满当前法术共鸣百分比倍率）：
///   丝之矛 1（每个目标）、灵丝风暴 3（单体）、十字绣 1（弹反反击时）、丝刃冲刺 1（单体）、
///   符文之怒 1（至少刻中 1 枚时随机 1 名中符文敌人；全空放不触发）、苍白之爪 1（普通伤害）；
/// - 追加伤害触发时播放紫电火花爆发，并按技能播放对应原版紫电雷纹音效；
/// - 激活【电枢球】蓝槽联动（由 ModelId <c>SILKSONG_MOD_CARD_HORNET_VOLT_FILAMENT</c> 判定）。
/// </summary>
public sealed class HornetVoltFilamentPower : ModPowerTemplate
{
    /// <summary>伏特丝灵丝技能增伤加法倍率（+25%）。</summary>
    public const decimal DamageBonusMultiplier = 0.25m;

    /// <summary>萨满纹章激活时灵丝技能增伤加法倍率（+40%）。</summary>
    public const decimal ShamanCrestBonusMultiplier = 0.40m;

    /// <summary>每次追加雷击的固定伤害。</summary>
    public const decimal BonusDamagePerTrigger = 5m;

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Single;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetVoltFilamentPowerIcon(),
            SilksongAssetPaths.VanillaHornetVoltFilamentPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetVoltFilamentPowerIcon(),
            SilksongAssetPaths.VanillaHornetVoltFilamentPowerIconPlaceholder));

    public override LocString Description => new(
        "powers",
        base.Id.Entry + (SilksongModSettings.HighCeilingMode ? ".description" : ".description_standard"));

    /// <summary>指定生物当前是否持有生效中的【伏特丝】。</summary>
    public static bool IsActiveFor(Creature? creature)
    {
        return creature != null
               && !creature.IsDead
               && creature.GetPower<HornetVoltFilamentPower>() != null;
    }

    /// <summary>
    /// 统一灵丝技能增伤倍率：基础 1.0 + 激活的萨满纹章当前法术共鸣增伤 + 生效中的伏特丝 0.25（加法叠加）。
    /// 供苍白之爪、十字绣反击、燃烧符文引爆等非标准伤害入口共用。
    /// </summary>
    public static decimal GetSilkSkillDamageMultiplier(Player? player)
    {
        if (player == null)
        {
            return 1m;
        }

        decimal multiplier = 1m;
        if (HornetCrestRules.GetActiveCrest(player) is HornetShamanCrest shamanCrest)
        {
            multiplier += shamanCrest.CurrentSilkSkillBonusMultiplier;
        }

        if (IsActiveFor(player.Creature))
        {
            multiplier += DamageBonusMultiplier;
        }

        return multiplier;
    }

    /// <summary>
    /// 灵丝技能伤害 +25%：当萨满纹章当前激活时，由 角色本体驱动器 <see cref="HornetCharacterCombatDriver.ModifyDamageMultiplicative"/>
    /// 统一返回 1.40 + 0.25 = 1.65（避免两个乘区相乘成 1.75）；否则由本 Power 返回 1.25。
    /// </summary>
    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (base.Owner?.Player == null
            || cardSource == null
            || !cardSource.IsMutable
            || cardSource.Owner != base.Owner.Player
            || !HornetCrestRules.IsSilkSkillCard(cardSource))
        {
            return 1m;
        }

        // 萨满纹章激活时由纹章统一合并为 1.4 + 0.25 的加法倍率，本 Power 返回 1 避免乘算。
        if (HornetCrestRules.GetActiveCrest(base.Owner.Player) is HornetShamanCrest)
        {
            return 1m;
        }

        return 1m + DamageBonusMultiplier;
    }

    /// <summary>
    /// 统一收集一次攻击结算中「实际受击且仍存活」的敌方目标（保持结果确定性顺序，去重）。
    /// </summary>
    public static List<Creature> CollectSurvivingEnemyTargets(AttackCommand? command)
    {
        List<Creature> targets = [];
        if (command?.Results == null)
        {
            return targets;
        }

        foreach (List<DamageResult> group in command.Results)
        {
            if (group == null)
            {
                continue;
            }

            foreach (DamageResult result in group)
            {
                Creature? receiver = result?.Receiver;
                if (receiver == null
                    || receiver.IsDead
                    || receiver.Side != MegaCrit.Sts2.Core.Combat.CombatSide.Enemy
                    || result!.TotalDamage <= 0)
                {
                    continue;
                }

                if (!ContainsReference(targets, receiver))
                {
                    targets.Add(receiver);
                }
            }
        }

        return targets;
    }

    /// <summary>
    /// 对指定存活目标追加 <paramref name="times"/> 次 5 点 <see cref="ValueProp.Unpowered"/> 伤害，
    /// 每次触发播放紫电火花爆发；可按需播放一次原版雷纹音效。
    /// </summary>
    public static async Task ApplyBonusDamageAsync(
        PlayerChoiceContext choiceContext,
        Creature? sourceOwner,
        IReadOnlyList<Creature>? targets,
        int times,
        bool playSfx = true,
        string? sfxPath = null)
    {
        if (sourceOwner == null
            || sourceOwner.IsDead
            || targets == null
            || targets.Count == 0
            || times <= 0
            || !IsActiveFor(sourceOwner))
        {
            return;
        }

        List<Creature> validTargets = [];
        for (int i = 0; i < targets.Count; i++)
        {
            Creature? target = targets[i];
            if (target != null
                && !target.IsDead
                && target.Side != sourceOwner.Side
                && !ContainsReference(validTargets, target))
            {
                validTargets.Add(target);
            }
        }

        if (validTargets.Count == 0)
        {
            return;
        }

        if (playSfx)
        {
            HornetCombatAudio.PlaySfxIfExists(sfxPath ?? SilksongAssetPaths.ToolVoltOverlaySfx);
        }

        // 追加雷击伤害同步乘以萨满当前法术共鸣百分比倍率（仍为普通伤害，不改强制真实伤害）。
        decimal resonanceMultiplier = HornetShamanCrest.GetResonanceDamageMultiplier(sourceOwner.Player);
        decimal bonusDamage = resonanceMultiplier == 1m
            ? BonusDamagePerTrigger
            : Math.Round(BonusDamagePerTrigger * resonanceMultiplier, MidpointRounding.AwayFromZero);

        for (int trigger = 0; trigger < times; trigger++)
        {
            if (sourceOwner.IsDead)
            {
                break;
            }

            for (int i = 0; i < validTargets.Count; i++)
            {
                Creature target = validTargets[i];
                if (target.IsDead)
                {
                    continue;
                }

                Vector2? center = HornetCombatVfx.GetCreatureCenter(target);
                if (center.HasValue)
                {
                    HornetCombatVfx.PlayVoltArcBurst(center.Value, 0.85f);
                }

                await CreatureCmd.Damage(
                    choiceContext,
                    target,
                    bonusDamage,
                    ValueProp.Unpowered,
                    sourceOwner,
                    null,
                    null);
            }
        }
    }

    private static bool ContainsReference(List<Creature> list, Creature creature)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (ReferenceEquals(list[i], creature))
            {
                return true;
            }
        }

        return false;
    }
}
