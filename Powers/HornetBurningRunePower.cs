using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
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
/// 大黄蜂【燃烧符文】状态（<see cref="PowerType.Debuff"/>、<see cref="PowerStackType.Counter"/>）：
/// - <see cref="PowerModel.Amount"/> = 当前符文枚数；内部累计引爆总伤每刻入 1 枚按符文之怒当前基础伤害 10(13) 累加，
///   并累计每枚对应的 1 层虚弱；
/// - 引爆时机 1：玩家下回合开始时引爆（<see cref="BeforeSideTurnStart"/>），随后施加的【虚弱】作用于敌人接下来的行动；
/// - 引爆时机 2：目标受到灵丝技能伤害时立即引爆（排除「符文之怒」自身）；
/// - 引爆时先取出枚数与总伤并移除自身（含防重入守卫），总伤按统一灵丝技能增伤倍率（萨满 +40% / 伏特丝 +25%，
///   加法叠加，四舍五入取整）加成后一次性造成【强制真实伤害】（<c>cardSource: null</c>，仍再乘灵魂挥霍独立乘区）
///   并施加等量层数【虚弱】；防重入锁 + cardSource 为空双保险杜绝连锁引爆。
/// </summary>
public sealed class HornetBurningRunePower : ModPowerTemplate
{
    /// <summary>常驻织者符文标记的全局唯一键（与符文之怒刻录阶段共享）。</summary>
    public const string RuneMarkerKey = "burning_rune";

    private const float BlastFps = 20f;
    private const float BlastPingFps = 22f;
    private const float BlastThreadsFps = 22f;

    private sealed class Data
    {
        /// <summary>当前累计引爆总伤。</summary>
        public decimal QueuedDamage;

        /// <summary>当前累计引爆施加的虚弱总层数（每枚固定 1 层）。</summary>
        public int QueuedWeak;

        /// <summary>防重入守卫：引爆过程中禁止再次引爆。</summary>
        public bool Detonating;
    }

    public override PowerType Type => PowerType.Debuff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetBurningRunePowerIcon(),
            SilksongAssetPaths.VanillaHornetBurningRunePowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetBurningRunePowerIcon(),
            SilksongAssetPaths.VanillaHornetBurningRunePowerIconPlaceholder));

    protected override object InitInternalData()
    {
        return new Data();
    }

    /// <summary>当前累计引爆总伤（规范实例无内部数据时返回 0）。</summary>
    public decimal QueuedDamage => base.IsMutable ? GetInternalData<Data>().QueuedDamage : 0m;

    /// <summary>当前累计引爆施加的虚弱总层数（规范实例返回 0）。</summary>
    public int QueuedWeak => base.IsMutable ? GetInternalData<Data>().QueuedWeak : 0;

    /// <summary>动态描述：战斗内显示符文枚数、累计引爆总伤与虚弱层数；规范模板预览返回通用规则文案。</summary>
    public override LocString Description
    {
        get
        {
            if (!base.IsMutable)
            {
                return new LocString("powers", base.Id.Entry + ".preview");
            }

            LocString description = new("powers", base.Id.Entry + ".description");
            decimal displayedDamage = QueuedDamage;
            if (base.IsMutable)
            {
                displayedDamage = Math.Round(
                    displayedDamage * HornetVoltFilamentPower.GetSilkSkillDamageMultiplier(base.Applier?.Player),
                    MidpointRounding.AwayFromZero);
            }

            description.Add("RuneDamage", (int)displayedDamage);
            description.Add("Weak", QueuedWeak);
            return description;
        }
    }

    /// <summary>累加一枚符文对应的引爆伤害。</summary>
    public void AddQueuedDamage(decimal amount)
    {
        if (amount <= 0m)
        {
            return;
        }

        GetInternalData<Data>().QueuedDamage += amount;
    }

    /// <summary>刻入 1 枚燃烧符文：施加/叠加 1 层本 Power 并累加该枚对应的引爆伤害与虚弱层数；返回是否成功施加。</summary>
    public static async Task<bool> ApplyRuneAsync(
        PlayerChoiceContext choiceContext,
        Creature target,
        decimal runeDamage,
        int weakPerRune,
        Creature? applier,
        CardModel? cardSource)
    {
        if (target == null || target.IsDead || !target.CanReceivePowers)
        {
            return false;
        }

        HornetBurningRunePower? power = await PowerCmd.Apply<HornetBurningRunePower>(
            choiceContext,
            target,
            1m,
            applier,
            cardSource);
        if (power == null)
        {
            return false;
        }

        power.AddQueuedDamage(runeDamage);
        power.GetInternalData<Data>().QueuedWeak += System.Math.Max(0, weakPerRune);
        return true;
    }

    /// <summary>Buff 被移除（引爆 / 净化 / 死亡）时兜底销毁常驻织者符文标记。</summary>
    public override Task AfterRemoved(Creature oldOwner)
    {
        HornetCombatVfx.RemovePersistentMarker(oldOwner, RuneMarkerKey);
        return Task.CompletedTask;
    }

    /// <summary>引爆时机 1：玩家下回合开始。</summary>
    public override async Task BeforeSideTurnStart(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side == CombatSide.Player)
        {
            await DetonateAsync(choiceContext);
        }
    }

    /// <summary>引爆时机 2：目标受到灵丝技能伤害时（排除「符文之怒」自身）。</summary>
    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target != base.Owner
            || cardSource == null
            || !HornetCrestRules.IsSilkSkillCard(cardSource)
            || ReferenceEquals(cardSource.GetType(), typeof(HornetRuneRage)))
        {
            return;
        }

        if (GetInternalData<Data>().Detonating)
        {
            return;
        }

        await DetonateAsync(choiceContext);
    }

    private async Task DetonateAsync(PlayerChoiceContext choiceContext)
    {
        Data data = GetInternalData<Data>();
        if (data.Detonating)
        {
            return;
        }

        Creature owner = base.Owner;
        int count = Amount;
        decimal totalDamage = data.QueuedDamage;
        int totalWeak = data.QueuedWeak;
        Creature? applier = base.Applier;
        bool voltActive = HornetVoltFilamentPower.IsActiveFor(applier);

        // 引爆开头先安全移除常驻符文标记（无论后续 Power 移除路径如何）。
        HornetCombatVfx.RemovePersistentMarker(owner, RuneMarkerKey);

        if (owner.IsDead || (count <= 0 && totalDamage <= 0m))
        {
            await PowerCmd.Remove(this);
            return;
        }

        data.Detonating = true;
        try
        {
            // 先移除自身，防止后续伤害钩子递归引爆；AfterRemoved 亦会兜底清理标记。
            await PowerCmd.Remove(this);

            // 移除标记与自身 Power 后：在目标中心同步播放引爆特效并播放音效。
            if (!owner.IsDead)
            {
                Vector2? center = HornetCombatVfx.GetCreatureCenter(owner);
                if (center.HasValue)
                {
                    if (HornetCombatVfx.HasFrames(RuneBlastFrame))
                    {
                        HornetCombatVfx.PlayAtPosition(
                            center.Value,
                            RuneBlastFrame,
                            fps: BlastFps,
                            scale: 0.95f,
                            rotationRadians: 0f,
                            loops: 1);
                    }

                    if (HornetCombatVfx.HasFrames(BlastPingFrame))
                    {
                        HornetCombatVfx.PlayAtPosition(
                            center.Value,
                            BlastPingFrame,
                            fps: BlastPingFps,
                            scale: 0.75f,
                            rotationRadians: 0f,
                            loops: 1);
                    }

                    if (HornetCombatVfx.HasFrames(BlastThreadsFrame))
                    {
                        HornetCombatVfx.PlayAtPosition(
                            center.Value,
                            BlastThreadsFrame,
                            fps: BlastThreadsFps,
                            scale: 1.1f,
                            rotationRadians: 0f,
                            loops: 1);
                    }

                    if (voltActive && HornetCombatVfx.HasFrames(ZapRuneFrame))
                    {
                        // 伏特丝：符文引爆时以 Additive 叠播紫电符文环（rune_rage_zap，8 帧 @20 FPS）。
                        HornetCombatVfx.PlayAtPosition(
                            center.Value,
                            ZapRuneFrame,
                            fps: 20f,
                            scale: 0.85f,
                            rotationRadians: 0f,
                            loops: 1,
                            additive: true);
                    }
                }

                HornetCombatAudio.PlaySfxIfExists(
                    voltActive ? SilksongAssetPaths.ToolVoltRuneSfx : SilksongAssetPaths.RuneRageSfx);
            }

            // 极短节拍对齐引爆伤害与虚弱结算。
            await Cmd.CustomScaledWait(0.05f, 0.08f);

            if (!owner.IsDead && totalDamage > 0m)
            {
                // 引爆伤害吃统一灵丝技能增伤（萨满 +40% / 伏特丝 +25%，加法叠加最高 ×1.65，四舍五入）。
                decimal multiplier = HornetVoltFilamentPower.GetSilkSkillDamageMultiplier(applier?.Player);
                decimal boostedDamage = Math.Round(totalDamage * multiplier, MidpointRounding.AwayFromZero);
                if (SilksongModSettings.HighCeilingMode)
                {
                    await HornetTrueDamageRules.DealForcedTrueDamageAsync(
                        choiceContext,
                        owner,
                        boostedDamage,
                        applier,
                        null);
                }
                else
                {
                    await CreatureCmd.Damage(choiceContext, owner, boostedDamage, ValueProp.Unpowered, applier, null, null);
                }
            }

            if (!owner.IsDead && totalWeak > 0 && owner.CanReceivePowers)
            {
                await PowerCmd.Apply<WeakPower>(choiceContext, owner, totalWeak, applier, null);
            }
        }
        finally
        {
            data.Detonating = false;
        }
    }

    private static string RuneBlastFrame(int index) =>
        SilksongAssetPaths.SpellVfxFrame("rune_rage/rune_blast", "rune_blast", index);

    private static string BlastPingFrame(int index) =>
        SilksongAssetPaths.SpellVfxFrame("rune_rage/blast_ping", "blast_ping", index);

    private static string BlastThreadsFrame(int index) =>
        SilksongAssetPaths.SpellVfxFrame("rune_rage/blast_threads", "blast_threads", index);

    private static string ZapRuneFrame(int index) =>
        index < 8 ? SilksongAssetPaths.ZapVfxFrame("rune_rage_zap", index) : string.Empty;
}
