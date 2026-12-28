using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using SilksongMod.Powers;
using SilksongMod.Vfx;

using MegaCrit.Sts2.Core.HoverTips;
namespace SilksongMod.Cards;

/// <summary>
/// 女巫纹章专属 `[女巫]缚丝`：0 费 / 5 丝，技能，锁定不可删/变/入白槽；
/// <b>完全替换基础格挡与基础回血</b>（不产生标准 8(12) 格挡 / 5(7) 回血，也不计入 1/2/4 缚丝回血配额）：
/// - 专属演出：突进至敌阵前方 → 播放原版 bind_charge_witch 蜷身蓄力 → 约 0.22s 时在突进到位后的实际位置
///   播放 1 份原版 11 帧黑藤甩抽（flail_00..10，20 FPS）并播放原版爆裂音效 → 结算扭曲虹吸 / 格挡 / 回血后
///   平滑撤回原位并恢复 idle（跳过通用 hunter_bind 白丝演出）；
/// - 扭曲虹吸：遍历 <c>CombatState.HittableEnemies</c> 中所有持有 <see cref="HornetTwistedRootsPower"/> 的存活敌人，
///   对每名敌人造成「其扭曲根须层数 × <c>Multiplier</c>（3/4）」点伤害（不清除扭曲根须）；
/// - 累计实际造成的总伤害（<see cref="DamageResult.TotalDamage"/> 之和）：
///   若 &gt; 0，则获得等量格挡（<see cref="ValueProp.Unpowered"/>），并按总伤 20% 回复生命（不计入回血配额，
///   总伤 ≥ 5 时至少回复 1 点）。
/// </summary>
public sealed class HornetWitchBind : HornetCrestBindCard, IHornetLockedDeckCard
{
    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            HoverTipFactory.FromPower<HornetTwistedRootsPower>(),
            HoverTipFactory.Static(StaticHoverTip.Block));

    private const string MultiplierVar = "Multiplier";
    private const decimal HealFraction = 0.2m;
    private const int MinimumHealThresholdTotalDamage = 5;

    public HornetWitchBind()
        : base("silksong_mod_card_hornet_witch_bind")
    {
    }

    protected override bool UsesStandardBindCore => false;

    protected override bool UsesStandardBindHealQuota => false;

    private const float LungeDuration = 0.16f;
    private const float ChargeBurstDelayFast = 0.18f;
    private const float ChargeBurstDelayNormal = 0.22f;
    private const float PostBurstWaitFast = 0.10f;
    private const float PostBurstWaitNormal = 0.14f;
    private const float RestoreDuration = 0.18f;
    private const float TorsoVerticalCenterOffset = -12f;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DynamicVar(MultiplierVar, 3m)
    ];

    /// <summary>
    /// 女巫缚丝专属表现：冲刺至敌阵中央（1 敌重合、2 敌取中点、3 敌取中间敌人）→ bind_charge_witch 蓄力 →
    /// 0.22s 在落点中心播放原版 11 帧黑藤甩抽 + 原版音效 → 执行扭曲虹吸全部段结算 → 平滑撤回原站位并恢复 idle；
    /// finally 必兜底归位与恢复本体。
    /// </summary>
    protected override async Task PlayBindPresentationAsync(
        Player owner,
        PlayerChoiceContext choiceContext,
        CardPlay cardPlay,
        int totalCount,
        bool canHealThisPlay)
    {
        if (owner?.Creature == null || owner.Creature.IsDead)
        {
            return;
        }

        HornetCreatureVisuals? visuals = HornetCreatureVisuals.TryGetForCreature(owner.Creature);
        ICombatState? combatState = base.CombatState;
        Vector2? playerCenter = HornetCombatVfx.GetCreatureCenter(owner.Creature);
        Vector2? targetCenter = ResolveBindJumpTarget(owner.Creature, combatState);

        try
        {
            // 1) 直接突进至敌阵落点中心（不走近战前冲的水平截停/距离上限，真正与目标或敌阵中点重合）。
            if (visuals != null && targetCenter.HasValue)
            {
                visuals.TweenVisualToGlobalPosition(targetCenter.Value, LungeDuration);
                await Cmd.CustomScaledWait(LungeDuration * 0.8f, LungeDuration);
            }

            if (owner.Creature.IsDead || CombatManager.Instance.IsOverOrEnding)
            {
                return;
            }

            // 2) 播放原版 BindCharge_Witch 蜷身蓄力（10 帧 @18 FPS）。
            HornetCreatureVisuals.TryPlayForCreature(
                owner.Creature,
                HornetCreatureVisuals.BindChargeWitchAnimName,
                vfxName: null,
                sfxPath: null,
                fps: HornetCreatureVisuals.BindChargeWitchFps);

            await Cmd.CustomScaledWait(ChargeBurstDelayFast, ChargeBurstDelayNormal);

            if (owner.Creature.IsDead || CombatManager.Instance.IsOverOrEnding)
            {
                return;
            }

            // 3) 约 0.22s 时在突进到位的大黄蜂实际世界坐标（躯干中心微调）播放原版 11 帧黑藤甩抽 + 音效。
            Vector2? burstOrigin = targetCenter.HasValue
                ? targetCenter.Value + new Vector2(0f, TorsoVerticalCenterOffset)
                : playerCenter;
            HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.WitchBindVineBurstSfx);
            if (burstOrigin.HasValue)
            {
                HornetCombatVfx.PlayWitchBindVineBurst(burstOrigin.Value);
            }

            // 4) 结算扭曲虹吸伤害、获得等量格挡与 20% 回血（保留两层监听与多段执行语义）。
            await ExecuteBindSegmentsAsync(owner, choiceContext, cardPlay, totalCount, canHealThisPlay);

            if (owner.Creature.IsDead || CombatManager.Instance.IsOverOrEnding)
            {
                return;
            }

            // 短暂收势等待，让黑藤甩抽高潮完成后再撤回原位（特效继续留在突进落点播完）。
            await Cmd.CustomScaledWait(PostBurstWaitFast, PostBurstWaitNormal);
        }
        finally
        {
            if (visuals != null && GodotObject.IsInstanceValid(visuals))
            {
                bool combatStillRunning = CombatManager.Instance.IsInProgress
                                          && !CombatManager.Instance.IsOverOrEnding;
                if (combatStillRunning)
                {
                    visuals.RestoreVisualPosition(RestoreDuration);
                    await Cmd.CustomScaledWait(RestoreDuration * 0.8f, RestoreDuration);
                }
                else
                {
                    visuals.ResetVisualPositionImmediate();
                }
            }

            if (owner.Creature != null
                && !owner.Creature.IsDead
                && CombatManager.Instance.IsInProgress
                && !CombatManager.Instance.IsOverOrEnding)
            {
                // 显式恢复 Idle，避免尚处于蓄力帧时停在非待机姿态。
                HornetCreatureVisuals.TryPlayForCreature(
                    owner.Creature,
                    "Idle",
                    vfxName: null,
                    sfxPath: null,
                    fps: 12f);
            }
        }
    }

    /// <summary>
    /// 按敌阵实际站位计算落点：收集全部存活敌人中心点并按 X 升序排序：
    /// 1 敌与该敌重合；2 敌取两敌中点；3 敌取正中间敌人中心（一般地：奇数取中位，偶数取中间两敌中点）；
    /// 无存活敌人时回退敌阵中心。
    /// </summary>
    private static Vector2? ResolveBindJumpTarget(Creature ownerCreature, ICombatState? combatState)
    {
        if (combatState == null)
        {
            return null;
        }

        List<Vector2> enemyCenters = [];
        IReadOnlyList<Creature>? enemies = combatState.HittableEnemies;
        if (enemies != null)
        {
            foreach (Creature enemy in enemies)
            {
                if (enemy == null || enemy.IsDead || enemy.Side == ownerCreature.Side)
                {
                    continue;
                }

                Vector2? center = HornetCombatVfx.GetCreatureCenter(enemy);
                if (center.HasValue)
                {
                    enemyCenters.Add(center.Value);
                }
            }
        }

        if (enemyCenters.Count == 0)
        {
            return HornetCombatVfx.GetEnemySideCenter(combatState);
        }

        enemyCenters.Sort((a, b) => a.X.CompareTo(b.X));
        int mid = enemyCenters.Count / 2;
        return (enemyCenters.Count % 2 == 1)
            ? enemyCenters[mid]
            : (enemyCenters[mid - 1] + enemyCenters[mid]) * 0.5f;
    }

    protected override async Task OnAfterStandardBindAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null)
        {
            return;
        }

        ICombatState? combatState = base.CombatState;
        if (combatState == null)
        {
            return;
        }

        int multiplier = Math.Max(1, base.DynamicVars[MultiplierVar].IntValue);

        // 先快照持有扭曲根须的存活敌人，避免多段伤害结算中列表变化导致遍历异常。
        List<Creature> rootedEnemies = [];
        IReadOnlyList<Creature> enemies = combatState.HittableEnemies;
        if (enemies != null)
        {
            foreach (Creature enemy in enemies)
            {
                if (enemy == null || enemy.IsDead)
                {
                    continue;
                }

                HornetTwistedRootsPower? roots = enemy.GetPower<HornetTwistedRootsPower>();
                if (roots != null && roots.Amount > 0)
                {
                    rootedEnemies.Add(enemy);
                }
            }
        }

        int totalDamage = 0;
        foreach (Creature enemy in rootedEnemies)
        {
            if (enemy.IsDead)
            {
                continue;
            }

            HornetTwistedRootsPower? roots = enemy.GetPower<HornetTwistedRootsPower>();
            if (roots == null || roots.Amount <= 0)
            {
                continue;
            }

            decimal damage = roots.Amount * (decimal)multiplier;
            AttackCommand command = await DamageCmd.Attack(damage)
                .FromCard(this, cardPlay)
                .WithNoAttackerAnim()
                .Targeting(enemy)
                .Execute(choiceContext);

            if (command?.Results == null)
            {
                continue;
            }

            foreach (List<DamageResult> group in command.Results)
            {
                if (group == null)
                {
                    continue;
                }

                foreach (DamageResult result in group)
                {
                    if (result != null)
                    {
                        totalDamage += result.TotalDamage;
                    }
                }
            }
        }

        if (totalDamage <= 0)
        {
            return;
        }

        await CreatureCmd.GainBlock(base.Owner.Creature, totalDamage, ValueProp.Unpowered, cardPlay);

        decimal heal = Math.Round(totalDamage * HealFraction, MidpointRounding.AwayFromZero);
        if (totalDamage >= MinimumHealThresholdTotalDamage && heal < 1m)
        {
            heal = 1m;
        }

        if (heal > 0m)
        {
            // 吸血不计入 HornetBindRules 的 1/2/4 回血配额。
            await CreatureCmd.Heal(base.Owner.Creature, heal);
        }
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars[MultiplierVar].UpgradeValueBy(1m);
    }
}
