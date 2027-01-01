using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Mechanics;
using SilksongMod.Characters;
using SilksongMod.Powers;
using SilksongMod.Vfx;

namespace SilksongMod.Cards;

/// <summary>
/// 白卡「丝之矛」（Silk Spear）：0 费 / 3 丝，攻击，对全体敌人造成 10(14) 点【强制真实伤害】；
/// 伏特丝追加 1 次 5 点伤害（按每个受击存活敌人各结算 1 次）。
/// 源码级三段式场景演出（全程 try...finally 必归位）：
/// - 段 1：NeedleThrow AnticG（5 帧 / 14 fps）+ 原版前摇音效 hornet_silk_spear_antic.wav；
/// - 段 2：NeedleThrow Throwing（4 帧 / 12 fps）+ hornet_silk_spear.wav + 身前 burst（3 帧 / 16 fps）
///   + 原版 Needle_Throw_Simple 三轨：贯穿丝矛光束 beam（12 帧 / 18 fps）+ 丝线牵引回拉 thread（8 帧 / 15 fps）+ 飞刃弹道；
/// - 段 3：NeedleThrow Catch（2 帧 / 10 fps）+ 原版接针音效 hornet_needle_catch.wav + 轻微后坐回弹并归位。
/// </summary>
public sealed class HornetSilkSpear : HornetSilkSkillCard
{
    public const string AnimName = "silk_spear";
    private const string AnticAnimName = "silk_spear_antic";
    private const string ThrowingAnimName = "silk_spear_throwing";
    private const string CatchAnimName = "silk_spear_catch";

    private const float AnticFps = 22f;
    private const float ThrowingFps = 20f;
    private const float CatchFps = 18f;
    private const float BurstFps = 24f;
    private const float BeamFps = 24f;
    private const float ThreadFps = 22f;
    private const float BladeTravelDuration = 0.14f;
    private const float BeamExtension = 240f;
    private const float CatchRecoilX = -26f;
    private static readonly Vector2 BurstOffset = new(64f, 0f);

    public HornetSilkSpear()
        : base(0, CardType.Attack, CardRarity.Common, TargetType.AllEnemies, "silksong_mod_card_hornet_silk_spear", silkCost: 3)
    {
    }

    protected override bool ModeDependentForcedTrueDamageKeyword => true;

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        SilksongModSettings.HighCeilingMode
            ? [SilkKeywords.ForcedTrueDamageKeyword]
            : [];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new ModeAwareSilkSkillDamageVar(10m, 14m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ICombatState? combatState = base.CombatState;
        var owner = base.Owner;
        if (owner == null || combatState == null)
        {
            return;
        }

        HornetCreatureVisuals? visuals = HornetCreatureVisuals.TryGetForCreature(owner.Creature);
        bool voltActive = HornetVoltFilamentPower.IsActiveFor(owner.Creature);

        try
        {
            // ===== 段 1：蓄力前摇（NeedleThrow AnticG，5 帧 / 14 fps ≈ 0.36s） =====
            HornetCreatureVisuals.TryPlayForCreature(
                owner.Creature,
                AnticAnimName,
                vfxName: null,
                sfxPath: SilksongAssetPaths.SilkSpearAnticSfx,
                fps: AnticFps);
            await Cmd.CustomScaledWait(0.20f, 0.24f);

            // ===== 段 2：投矛贯穿 + 丝线牵引回拉（Needle_Throw_Simple 三轨） =====
            HornetCreatureVisuals.TryPlayForCreature(
                owner.Creature,
                ThrowingAnimName,
                vfxName: null,
                sfxPath: SilksongAssetPaths.SilkSpearSfx,
                fps: ThrowingFps,
                loop: true);

            bool hasBeamFrames = HornetCombatVfx.HasFrames(BeamFrame);
            bool hasThreadFrames = HornetCombatVfx.HasFrames(ThreadFrame);
            bool hasBurstFrames = HornetCombatVfx.HasFrames(BurstFrame);
            bool hasBladeFrames = HornetCombatVfx.HasFrames(BladeFrame);
            bool hasCustomVfx = hasBeamFrames || hasThreadFrames || hasBurstFrames || hasBladeFrames;
            bool voltSfxPlayed = false;

            Vector2? playerCenterOpt = HornetCombatVfx.GetCreatureCenter(owner.Creature);
            Vector2? enemyCenterOpt = HornetCombatVfx.GetEnemySideCenter(combatState);

            if (hasCustomVfx && playerCenterOpt.HasValue)
            {
                Vector2 start = playerCenterOpt.Value;

                if (hasBurstFrames)
                {
                    HornetCombatVfx.PlayAtPosition(
                        start + BurstOffset,
                        BurstFrame,
                        fps: BurstFps,
                        scale: 1.15f,
                        rotationRadians: 0f,
                        loops: 1);
                }

                if (enemyCenterOpt.HasValue)
                {
                    Vector2 enemyCenter = enemyCenterOpt.Value;
                    Vector2 direction = enemyCenter - start;
                    if (direction.LengthSquared() < 0.01f)
                    {
                        direction = Vector2.Right;
                    }

                    direction = direction.Normalized();
                    Vector2 end = enemyCenter + direction * BeamExtension;

                    // 轨道 1：丝矛贯穿光束（needle_throw_in_place 尖端朝左，spriteFacesLeft=true）。
                    if (hasBeamFrames)
                    {
                        HornetCombatVfx.PlayBeam(
                            start,
                            end,
                            BeamFrame,
                            fps: BeamFps,
                            scale: 1f,
                            spriteFacesLeft: true,
                            fitLength: true);
                    }

                    // 伏特丝：沿同一条贯穿轨迹以 Additive 叠播顺电雷纹束（silk_spear_zap，12 帧 @24 FPS）。
                    if (voltActive && HornetCombatVfx.HasFrames(ZapBeamFrame))
                    {
                        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolVoltOverlaySfx);
                        voltSfxPlayed = true;
                        HornetCombatVfx.PlayBeam(
                            start,
                            end,
                            ZapBeamFrame,
                            fps: 24f,
                            scale: 1f,
                            spriteFacesLeft: true,
                            fitLength: true,
                            additive: true);
                    }

                    // 轨道 2：丝线牵引与回拉（needle_throw_thread_double_frames 原版 8 帧顺序）。
                    if (hasThreadFrames)
                    {
                        HornetCombatVfx.PlayBeam(
                            start,
                            end,
                            ThreadFrame,
                            fps: ThreadFps,
                            scale: 1.05f,
                            spriteFacesLeft: true,
                            fitLength: true);
                    }

                    // 轨道 3：同路线高速飞刃（silkspear_blade 尖端朝右）。
                    if (hasBladeFrames)
                    {
                        HornetCombatVfx.PlayProjectile(
                            start,
                            end,
                            appearFrames: null,
                            flyFrames: BladeFrame,
                            impactFrames: null,
                            hoverDuration: 0f,
                            travelDuration: BladeTravelDuration,
                            fps: 20f,
                            scale: 1f,
                            spriteFacesLeft: false);
                    }
                }
            }

            await Cmd.CustomScaledWait(0.16f, 0.20f);

            if (voltActive && !voltSfxPlayed)
            {
                HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolVoltOverlaySfx);
            }

            decimal rawDamage = base.IsUpgraded ? 14m : 10m;
            if (SilksongModSettings.HighCeilingMode)
            {
                decimal baseDamage = System.Math.Round(
                    rawDamage * HornetVoltFilamentPower.GetSilkSkillDamageMultiplier(owner),
                    System.MidpointRounding.AwayFromZero);
                List<Creature> hitTargets = [];
                IReadOnlyList<Creature>? hittable = combatState.HittableEnemies;
                if (hittable != null)
                {
                    for (int i = 0; i < hittable.Count; i++)
                    {
                        Creature? enemy = hittable[i];
                        if (enemy == null || enemy.IsDead || enemy.Side == owner.Creature.Side)
                        {
                            continue;
                        }

                        await HornetTrueDamageRules.DealForcedTrueDamageAsync(
                            choiceContext,
                            enemy,
                            baseDamage,
                            owner.Creature,
                            this,
                            hitVfx: hasCustomVfx ? null : "vfx/vfx_attack_slash");
                        if (!enemy.IsDead)
                        {
                            bool already = false;
                            for (int j = 0; j < hitTargets.Count; j++)
                            {
                                if (ReferenceEquals(hitTargets[j], enemy))
                                {
                                    already = true;
                                    break;
                                }
                            }

                            if (!already)
                            {
                                hitTargets.Add(enemy);
                            }
                        }
                    }
                }

                if (voltActive && owner.Creature is Creature ownerCreature && hitTargets.Count > 0)
                {
                    await HornetVoltFilamentPower.ApplyBonusDamageAsync(
                        choiceContext,
                        ownerCreature,
                        hitTargets,
                        1,
                        playSfx: false);
                }
            }
            else
            {
                var attack = DamageCmd.Attack(rawDamage)
                    .FromCard(this, cardPlay)
                    .WithNoAttackerAnim()
                    .TargetingAllOpponents(combatState);
                if (!hasCustomVfx)
                {
                    attack = attack.WithHitFx("vfx/vfx_attack_slash");
                }

                AttackCommand command = await attack.Execute(choiceContext);
                if (voltActive && owner.Creature is Creature ownerCreature)
                {
                    List<Creature> hitTargets = HornetVoltFilamentPower.CollectSurvivingEnemyTargets(command);
                    await HornetVoltFilamentPower.ApplyBonusDamageAsync(
                        choiceContext,
                        ownerCreature,
                        hitTargets,
                        1,
                        playSfx: false);
                }
            }

            // 等待丝线回拉动画完整走完后再接针。
            if (CombatManager.Instance.IsInProgress && !CombatManager.Instance.IsOverOrEnding)
            {
                await Cmd.CustomScaledWait(0.24f, 0.30f);

                // ===== 段 3：接针回弹（NeedleThrow Catch + hornet_needle_catch.wav + 轻度后坐） =====
                HornetCreatureVisuals.TryPlayForCreature(
                    owner.Creature,
                    CatchAnimName,
                    vfxName: null,
                    sfxPath: SilksongAssetPaths.SilkSpearCatchSfx,
                    fps: CatchFps);

                if (visuals != null && GodotObject.IsInstanceValid(visuals) && playerCenterOpt.HasValue)
                {
                    visuals.TweenVisualToGlobalPosition(
                        playerCenterOpt.Value + new Vector2(CatchRecoilX, 0f),
                        0.08f);
                }

                await Cmd.CustomScaledWait(0.18f, 0.24f);
            }
        }
        finally
        {
            if (visuals != null && GodotObject.IsInstanceValid(visuals))
            {
                bool combatStillRunning = CombatManager.Instance.IsInProgress && !CombatManager.Instance.IsOverOrEnding;
                if (combatStillRunning)
                {
                    visuals.RestoreVisualPosition(0.12f);
                }
                else
                {
                    visuals.ResetVisualPositionImmediate();
                }
            }
        }
    }

    private static string BurstFrame(int index) =>
        SilksongAssetPaths.SpellVfxFrame("silk_spear/burst", "burst", index);

    private static string BeamFrame(int index) =>
        SilksongAssetPaths.SpellVfxFrame("silk_spear/beam", "beam", index);

    private static string ThreadFrame(int index) =>
        SilksongAssetPaths.SpellVfxFrame("silk_spear/thread", "thread", index);

    private static string BladeFrame(int index) =>
        index == 0 ? SilksongAssetPaths.SpellVfxFrame("silk_spear/blade", "blade", 0) : string.Empty;

    private static string ZapBeamFrame(int index) =>
        index < 12 ? SilksongAssetPaths.ZapVfxFrame("silk_spear_zap", index) : string.Empty;

    protected override void OnUpgrade()
    {
        // 基础/升级数值由 ModeAwareSilkSkillDamageVar 按 IsUpgraded 动态推导。
    }
}
