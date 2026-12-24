using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using SilksongMod.Powers;
using SilksongMod.Vfx;

namespace SilksongMod.Cards;

/// <summary>
/// 白卡「丝刃冲刺」（Sharp Dart）：1 费 / 4 灵丝，攻击，
/// 对全体敌人造成 12(16) 点伤害并抽 1(2) 张牌；
/// 每击碎 1 名敌人的格挡或击杀敌人（同一敌人同时破盾+击杀计 1 名），返还 1 点能量与 3 点灵丝。
/// 源码级三段式场景演出（全程 try...finally 必归位，本体全程可见）：
/// - 段 1：原地可见前摇 sharp_dart_antic（6 帧 / 24 fps，0 与 4 均为 0000）；
/// - 段 2：音效 + 起冲点 25 fps sharp_dart/burst 速度线 + 本体切 sharp_dart_charge（4 帧 / 24 fps）
///   沿水平方向高速冲到敌群最右侧存活敌人 X+180px，途中结算全体伤害并在每个受击敌人中心播 slash1/slash2；
/// - 段 3：抵达后播 sharp_dart_recover（1 帧 / 16 fps）急停；finally 必复显并在战斗中平滑归位，战斗结束立即归位。
/// </summary>
public sealed class HornetSilkBladeDash : HornetSilkSkillCard
{
    private const string AnticAnimName = "sharp_dart_antic";
    private const string ChargeAnimName = "sharp_dart_charge";
    private const string RecoverAnimName = "sharp_dart_recover";
    private const int SilkRefundPerTrigger = 3;
    private const float AnticFps = 24f;
    private const float ChargeFps = 24f;
    private const float RecoverFps = 24f;
    private const float BurstFps = 25f;
    private const float SlashFps = 25f;
    private const float BurstScale = 1.45f;
    // 原版 Silk Charge DashBurst 局部位移 0.38 unit × 64 px ≈ 24.3 px（向前冲方向略微偏前）。
    private const float BurstForwardOffset = 24f;
    private const float DashTravelDuration = 0.24f;
    private const float DashEndExtension = 180f;
    private const float RestoreDuration = 0.16f;

    /// <summary>确定性命中角度表（度），对应原版 Thread Sphere Slash 随机旋转的确定性替代。</summary>
    private static readonly float[] SlashAnglesDegrees = [-25f, 20f, -12f, 32f];

    /// <summary>确定性命中缩放表，对应原版 Thread Sphere Slash 1.1~1.6 随机缩放的确定性替代。</summary>
    private static readonly float[] SlashScales = [1.15f, 1.35f, 1.5f, 1.25f];

    public HornetSilkBladeDash()
        : base(1, CardType.Attack, CardRarity.Uncommon, TargetType.AllEnemies, "silksong_mod_card_hornet_silk_blade_dash")
    {
    }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(12m, ValueProp.Move),
        new CardsVar(1)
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
            // ===== 段 1：原地前摇（本体可见，6 帧 / 24 fps = 0.25s）+ 原版前摇音效 =====
            HornetCreatureVisuals.TryPlayForCreature(
                owner.Creature,
                AnticAnimName,
                vfxName: null,
                sfxPath: SilksongAssetPaths.SharpDartAnticSfx,
                fps: AnticFps);
            await Cmd.CustomScaledWait(0.22f, 0.26f);

            // ===== 段 2：高速横向穿怪（本体可见，禁止隐藏本体） =====
            HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.SilkBladeDashSfx);

            Vector2? playerCenter = HornetCombatVfx.GetCreatureCenter(owner.Creature);
            bool hasBurstFrames = HornetCombatVfx.HasFrames(BurstFrame);
            bool hasSlash1Frames = HornetCombatVfx.HasFrames(Slash1Frame);
            bool hasSlash2Frames = HornetCombatVfx.HasFrames(Slash2Frame);
            bool hasCustomVfx = hasBurstFrames || hasSlash1Frames || hasSlash2Frames;

            // 起冲速度线：对应原版 Silk Charge DashBurst（Air_sprint_lines，25 fps，5 帧）。
            if (playerCenter.HasValue && hasBurstFrames)
            {
                HornetCombatVfx.PlayAtPosition(
                    playerCenter.Value + new Vector2(BurstForwardOffset, 0f),
                    BurstFrame,
                    fps: BurstFps,
                    scale: BurstScale,
                    rotationRadians: 0f,
                    loops: 1);
            }

            // 本体切为冲刺动画（4 帧 / 24 fps，loop=true 覆盖整段穿怪过程）。
            HornetCreatureVisuals.TryPlayForCreature(
                owner.Creature,
                ChargeAnimName,
                vfxName: null,
                fps: ChargeFps,
                loop: true);

            Vector2? dashEndGlobal = ResolveDashEndGlobal(combatState, playerCenter);
            if (visuals != null
                && GodotObject.IsInstanceValid(visuals)
                && dashEndGlobal.HasValue)
            {
                // 保持 Y 与大黄蜂原中心持平，水平冲穿全部敌人到最右侧敌人 X+180px。
                visuals.TweenVisualToGlobalPosition(dashEndGlobal.Value, DashTravelDuration);
            }

            if (voltActive)
            {
                HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolVoltOverlaySfx);
                if (visuals != null && GodotObject.IsInstanceValid(visuals))
                {
                    visuals.PlayBodyFlash(new Color(0.86f, 0.52f, 1.0f, 1f), 0.28f);
                }

                if (playerCenter.HasValue
                    && dashEndGlobal.HasValue
                    && HornetCombatVfx.HasFrames(ZapChargeFrame))
                {
                    // 伏特丝：沿冲刺路径以 Additive 叠播紫电冲刺拖影（silk_charge_zap，4 帧 @24 FPS）。
                    HornetCombatVfx.PlayBeam(
                        playerCenter.Value,
                        dashEndGlobal.Value,
                        ZapChargeFrame,
                        fps: 24f,
                        scale: 0.85f,
                        spriteFacesLeft: true,
                        fitLength: true,
                        additive: true);
                }
            }

            // 冲刺过半时命中敌群并结算伤害（WithNoAttackerAnim 防止引擎插入默认 Attack 动画打断冲刺）。
            await Cmd.CustomScaledWait(0.11f, 0.13f);

            int slashCounter = 0;
            var attack = DamageCmd.Attack(base.DynamicVars.Damage.BaseValue)
                .FromCard(this, cardPlay)
                .WithNoAttackerAnim()
                .TargetingAllOpponents(combatState)
                .BeforeDamage(() =>
                {
                    PlayHitSlashes(combatState, ref slashCounter, hasSlash1Frames, hasSlash2Frames);
                    return Task.CompletedTask;
                });

            if (!hasCustomVfx)
            {
                attack = attack.WithHitFx("vfx/vfx_attack_slash");
            }

            AttackCommand command = await attack.Execute(choiceContext);

            // 等冲刺抵达终点后，仅闪过 1 帧极短急停过渡（24 fps ≈ 0.04s，不循环、不定格白影），随即自然切回清晰站姿。
            await Cmd.CustomScaledWait(0.08f, 0.11f);
            HornetCreatureVisuals.TryPlayForCreature(
                owner.Creature,
                RecoverAnimName,
                vfxName: null,
                fps: RecoverFps,
                loop: false);
            await Cmd.CustomScaledWait(0.04f, 0.05f);

            // 按目标 Creature 去重统计「击碎格挡或击杀」的敌方目标数（同时破盾+击杀仅计 1 名敌人）。
            HashSet<Creature> triggeredTargets = [];
            if (command?.Results != null)
            {
                foreach (List<DamageResult> group in command.Results)
                {
                    if (group == null)
                    {
                        continue;
                    }

                    foreach (DamageResult result in group)
                    {
                        Creature? receiver = result?.Receiver;
                        if (receiver == null || receiver.Side != CombatSide.Enemy)
                        {
                            continue;
                        }

                        if (result!.WasBlockBroken || result.WasTargetKilled)
                        {
                            triggeredTargets.Add(receiver);
                        }
                    }
                }
            }

            int triggerCount = triggeredTargets.Count;
            if (triggerCount > 0)
            {
                await PlayerCmd.GainEnergy(triggerCount, owner);
                await SilkResource.GainSilk(owner, triggerCount * SilkRefundPerTrigger, this);
            }

            if (voltActive && owner.Creature != null)
            {
                List<Creature> hitTargets = HornetVoltFilamentPower.CollectSurvivingEnemyTargets(command);
                await HornetVoltFilamentPower.ApplyBonusDamageAsync(
                    choiceContext,
                    owner.Creature,
                    hitTargets,
                    1,
                    playSfx: false);
            }

            await CardPileCmd.Draw(choiceContext, base.DynamicVars.Cards.BaseValue, owner);
        }
        finally
        {
            // ===== 必归位守卫：确保本体可见并回到 Idle；战斗中平滑归位，战斗结束/团灭立即归位 =====
            if (visuals != null && GodotObject.IsInstanceValid(visuals))
            {
                visuals.SetVisualBodyVisible(true);
                visuals.PlayCombatAction("Idle");
                bool combatStillRunning = CombatManager.Instance.IsInProgress && !CombatManager.Instance.IsOverOrEnding;
                if (combatStillRunning)
                {
                    visuals.RestoreVisualPosition(RestoreDuration);
                    await Cmd.CustomScaledWait(0.16f, 0.20f);
                }
                else
                {
                    visuals.ResetVisualPositionImmediate();
                }
            }
        }
    }

    /// <summary>
    /// 计算水平冲刺终点：最右侧存活敌人中心 X + 180px，Y 与大黄蜂原中心持平；无存活敌人时以前方 180px 兜底。
    /// </summary>
    private static Vector2? ResolveDashEndGlobal(ICombatState combatState, Vector2? playerCenter)
    {
        bool hasEnemy = false;
        float maxEnemyX = 0f;
        IReadOnlyList<Creature> enemies = combatState.HittableEnemies;
        if (enemies != null)
        {
            foreach (Creature enemy in enemies)
            {
                if (enemy == null || enemy.IsDead)
                {
                    continue;
                }

                Vector2? center = HornetCombatVfx.GetCreatureCenter(enemy);
                if (!center.HasValue)
                {
                    continue;
                }

                if (!hasEnemy)
                {
                    maxEnemyX = center.Value.X;
                    hasEnemy = true;
                }
                else
                {
                    maxEnemyX = Mathf.Max(maxEnemyX, center.Value.X);
                }
            }
        }

        float? y = playerCenter?.Y;
        if (!y.HasValue)
        {
            y = HornetCombatVfx.GetEnemySideCenter(combatState)?.Y;
        }

        if (!y.HasValue)
        {
            return null;
        }

        float endX = hasEnemy
            ? maxEnemyX + DashEndExtension
            : (playerCenter?.X ?? 0f) + DashEndExtension;
        return new Vector2(endX, y.Value);
    }

    /// <summary>
    /// 在每个当前存活敌人中心播放确定性 slash1 / slash2 命中斩击（25 fps，含确定性角度与缩放）。
    /// </summary>
    private static void PlayHitSlashes(
        ICombatState combatState,
        ref int slashCounter,
        bool hasSlash1Frames,
        bool hasSlash2Frames)
    {
        if (!hasSlash1Frames && !hasSlash2Frames)
        {
            return;
        }

        IReadOnlyList<Creature> enemies = combatState.HittableEnemies;
        if (enemies == null)
        {
            return;
        }

        foreach (Creature enemy in enemies)
        {
            if (enemy == null || enemy.IsDead)
            {
                continue;
            }

            Vector2? center = HornetCombatVfx.GetCreatureCenter(enemy);
            if (!center.HasValue)
            {
                continue;
            }

            int index = slashCounter++;
            bool useSlash1 = index % 2 == 0;
            if ((useSlash1 && !hasSlash1Frames) || (!useSlash1 && !hasSlash2Frames))
            {
                useSlash1 = !useSlash1;
            }

            if ((useSlash1 && !hasSlash1Frames) || (!useSlash1 && !hasSlash2Frames))
            {
                continue;
            }

            float angleDegrees = SlashAnglesDegrees[index % SlashAnglesDegrees.Length];
            float slashScale = SlashScales[index % SlashScales.Length];
            HornetCombatVfx.PlayAtPosition(
                center.Value,
                useSlash1 ? Slash1Frame : Slash2Frame,
                fps: SlashFps,
                scale: slashScale,
                rotationRadians: Mathf.DegToRad(angleDegrees),
                loops: 1);
        }
    }

    private static string BurstFrame(int index) =>
        SilksongAssetPaths.SpellVfxFrame("sharp_dart/burst", "burst", index);

    private static string Slash1Frame(int index) =>
        SilksongAssetPaths.SpellVfxFrame("thread_storm/slash1", "slash1", index);

    private static string Slash2Frame(int index) =>
        SilksongAssetPaths.SpellVfxFrame("thread_storm/slash2", "slash2", index);

    private static string ZapChargeFrame(int index) =>
        index < 4 ? SilksongAssetPaths.ZapVfxFrame("silk_charge_zap", index) : string.Empty;

    protected override void OnUpgrade()
    {
        base.DynamicVars.Damage.UpgradeValueBy(4m);
        base.DynamicVars.Cards.UpgradeValueBy(1m);
    }
}
