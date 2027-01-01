using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using SilksongMod.Powers;
using SilksongMod.Relics;
using SilksongMod.Vfx;

namespace SilksongMod.Cards;

/// <summary>
/// 白卡「苍白之爪」（Pale Nails）：0 费 / 4 灵丝，罕见攻击；
/// 一次性同时生成全部 4(5) 枚追踪灵爪（按固定扇形偏移与初始角同时浮现、后坐蓄力并齐射），
/// 全部飞向当前生命最低的存活敌人，在单次命中等待（约 0.38s）后<b>连续无间隔</b>结算
/// 全部 4(5) 次 <see cref="HornetTrueDamageRules.DealForcedTrueDamageAsync"/>（每次命中实时重新选取生命最低敌人，
/// 击杀后自动转火补刀），每道造成 5(7) 点【强制真实伤害】（无视格挡、减伤、无形与限伤/锁血），正常享受
/// 萨满纹章 +40% 与伏特丝 +25% 灵丝技能增伤（统一辅助加法叠加最高 ×1.65，四舍五入取整，卡面预览同步显示）；
/// 伏特丝追加 1 次 5 点普通伤害。
/// 原子结算 + finally 动画接管守卫：即使玩家在动画期间连续点击下一张牌，3 次强制真实伤害也会在本次出牌内
/// 100% 全部结算完成，且不会把下一张牌已接管的本体动画误切回 Idle / 误归位。
/// </summary>
public sealed class HornetPaleNails : HornetSilkSkillCard
{
    public const string AnimName = "pale_nails";
    private const string HitsVarName = "Hits";
    private const string IdleAnimName = "Idle";

    private const float CastBodyFps = 18f;
    private const float CastSilkFps = 20f;
    private const float BladeFps = 30f;
    private const float BladeHoverDuration = 0.05f;
    private const float BladeRecoilDistance = 32f;
    private const float BladeRecoilDuration = 0.05f;
    private const float BladeTravelDuration = 0.05f;
    private const float LiftOffsetY = -22f;

    /// <summary>4(5) 枚白爪的确定性浮现偏移（主角朝右时位于后上方扇形环绕）。</summary>
    private static readonly Vector2[] BladeSpawnOffsets =
    [
        new Vector2(-42f, -155f),
        new Vector2(-92f, -110f),
        new Vector2(-120f, -52f),
        new Vector2(-16f, -128f),
        new Vector2(-142f, -86f),
    ];

    /// <summary>4(5) 枚白爪的初始扇形朝向角（度）。</summary>
    private static readonly float[] BladeIdleAnglesDegrees = [175f, 160f, 145f, 188f, 130f];

    /// <summary>4(5) 枚白爪命中斩击的确定性角度微偏移（度），避免完全重叠难以辨认。</summary>
    private static readonly float[] BladeImpactAngleOffsetsDegrees = [-16f, 0f, 16f, -8f, 8f];

    public HornetPaleNails()
        : base(0, CardType.Attack, CardRarity.Uncommon, TargetType.AllEnemies, "silksong_mod_card_hornet_pale_nails")
    {
    }

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
    [
        SilkKeywords.ForcedTrueDamageKeyword
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new SilkSkillTrueDamageVar(5m),
        new ModeAwarePaleNailsHitsVar(HitsVarName)
    ];

    /// <summary>灵爪数量：标准固定 3 道；高上限 4(5) 道。</summary>
    private sealed class ModeAwarePaleNailsHitsVar : RepeatVar
    {
        public ModeAwarePaleNailsHitsVar(string name)
            : base(name, 3)
        {
        }

        public override void UpdateCardPreview(CardModel card, CardPreviewMode previewMode, Creature? target, bool runGlobalHooks)
        {
            bool high = SilksongModSettings.HighCeilingMode;
            bool actualUp = card.IsUpgraded;
            bool previewUp = previewMode == CardPreviewMode.Upgrade;
            BaseValue = high ? (actualUp ? 5 : 4) : 3;
            PreviewValue = high ? (previewUp ? 5 : (actualUp ? 5 : 4)) : 3;
        }
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ICombatState? combatState = base.CombatState;
        if (base.Owner == null || combatState == null)
        {
            return;
        }

        HornetCreatureVisuals? visuals = HornetCreatureVisuals.TryGetForCreature(base.Owner.Creature);
        Vector2? playerCenterOpt = HornetCombatVfx.GetCreatureCenter(base.Owner.Creature);
        bool voltActive = HornetVoltFilamentPower.IsActiveFor(base.Owner.Creature);

        try
        {
            // ===== 段 1：召唤蓄力（Silk Boss Needle Cast + hornet_mothers_needles_summon.wav + 微浮空） =====
            HornetCreatureVisuals.TryPlayForCreature(
                base.Owner.Creature,
                AnimName,
                vfxName: null,
                sfxPath: SilksongAssetPaths.PaleNailsSfx,
                fps: CastBodyFps);

            if (visuals != null && GodotObject.IsInstanceValid(visuals) && playerCenterOpt.HasValue)
            {
                visuals.TweenVisualToGlobalPosition(
                    playerCenterOpt.Value + new Vector2(0f, LiftOffsetY),
                    0.22f);
            }

            if (playerCenterOpt.HasValue && HornetCombatVfx.HasFrames(CastSilkFrame))
            {
                HornetCombatVfx.PlayAtPosition(
                    playerCenterOpt.Value + new Vector2(-24f, -64f),
                    CastSilkFrame,
                    fps: CastSilkFps,
                    scale: 1.05f,
                    rotationRadians: 0.082f,
                    loops: 1);
            }

            await Cmd.CustomScaledWait(0.24f, 0.30f);

            // ===== 段 2：4(5) 枚白爪同时浮现、后坐蓄力并齐射（单次命中等待约 0.38s） =====
            Vector2 playerCenter = playerCenterOpt ?? Vector2.Zero;
            int hits = Math.Max(1, SilksongModSettings.HighCeilingMode ? (base.IsUpgraded ? 5 : 4) : 3);
            decimal damage = Math.Round(
                base.DynamicVars.Damage.BaseValue
                * HornetVoltFilamentPower.GetSilkSkillDamageMultiplier(base.Owner),
                MidpointRounding.AwayFromZero);
            bool hasSlashImpact2 = !voltActive && HornetCombatVfx.HasFrames(SlashImpact2Frame);

            Creature? primaryTarget = FindLowestHpEnemy(combatState);
            if (primaryTarget == null)
            {
                return;
            }

            float fastHitWait = 0.28f;
            float standardHitWait = 0.36f;
            Vector2? targetCenterOpt = HornetCombatVfx.GetCreatureCenter(primaryTarget);
            if (playerCenterOpt.HasValue && targetCenterOpt.HasValue)
            {
                Vector2 targetPos = targetCenterOpt.Value;
                Vector2 dir = targetPos - playerCenter;
                float baseImpactAngle = dir.LengthSquared() > 0.01f ? dir.Angle() : 0f;

                float maxHitDelay = 0f;
                for (int i = 0; i < hits; i++)
                {
                    int bladeIndex = i;
                    Vector2 spawnPos = playerCenter + BladeSpawnOffsets[bladeIndex % BladeSpawnOffsets.Length];
                    float idleAngleRad = Mathf.DegToRad(BladeIdleAnglesDegrees[bladeIndex % BladeIdleAnglesDegrees.Length]);
                    float impactAngle = baseImpactAngle + Mathf.DegToRad(BladeImpactAngleOffsetsDegrees[bladeIndex % BladeImpactAngleOffsetsDegrees.Length]);

                    float hitDelay = HornetCombatVfx.PlayRecoilProjectile(
                        spawnPos,
                        targetPos,
                        appearFrames: voltActive ? ZapAppearFrame : AppearFrame,
                        hoverFrames: voltActive ? ZapIdleFrame : HoverFrame,
                        flyFrames: voltActive ? ZapFireFrame : FlyFrame,
                        impactFrames: voltActive ? ZapBurstFrame : ImpactFrame,
                        idleAngleRadians: idleAngleRad,
                        hoverDuration: BladeHoverDuration,
                        recoilDistance: BladeRecoilDistance,
                        recoilDuration: BladeRecoilDuration,
                        travelDuration: BladeTravelDuration,
                        fps: BladeFps,
                        scale: 1.05f,
                        spriteFacesLeft: true,
                        onLaunch: bladeIndex == 0
                            ? () => HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.PaleNailsShootSfx)
                            : null,
                        onImpact: () =>
                        {
                            HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.PaleNailsImpactSfx(bladeIndex));
                            if (voltActive)
                            {
                                if (bladeIndex == 0)
                                {
                                    HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolVoltOverlaySfx);
                                }
                            }
                            else if (hasSlashImpact2)
                            {
                                HornetCombatVfx.PlayAtPosition(
                                    targetPos,
                                    SlashImpact2Frame,
                                    fps: 28f,
                                    scale: 0.85f,
                                    rotationRadians: impactAngle,
                                    loops: 1);
                            }
                        },
                        hoverFps: voltActive ? 15f : 12f,
                        flyFps: voltActive ? 30f : -1f,
                        impactFps: voltActive ? 20f : 20f,
                        additive: voltActive);

                    if (hitDelay > maxHitDelay)
                    {
                        maxHitDelay = hitDelay;
                    }
                }

                if (maxHitDelay > 0f)
                {
                    // 快速模式保留 82% 总耗时，确保三爪浮现→后坐→齐射清晰可见且与命中结算对齐。
                    fastHitWait = maxHitDelay * 0.82f;
                    standardHitWait = maxHitDelay;
                }
            }

            // 单次命中等待（约 0.38s）：等待全部 4(5) 枚白爪齐射命中。
            await Cmd.CustomScaledWait(fastHitWait, standardHitWait);

            // ===== 段 3：原子结算——连续无间隔执行全部 4(5) 次强制真实伤害，每次实时重新选取最低血存活敌人 =====
            for (int i = 0; i < hits; i++)
            {
                Creature? target = FindLowestHpEnemy(combatState);
                if (target == null)
                {
                    break;
                }

                await HornetTrueDamageRules.DealForcedTrueDamageAsync(
                    choiceContext,
                    target,
                    damage,
                    base.Owner.Creature,
                    this,
                    hitVfx: null);
            }

            if (voltActive && base.Owner?.Creature != null)
            {
                Creature? bonusTarget = FindLowestHpEnemy(combatState);
                if (bonusTarget != null)
                {
                    await HornetVoltFilamentPower.ApplyBonusDamageAsync(
                        choiceContext,
                        base.Owner.Creature,
                        new List<Creature> { bonusTarget },
                        1,
                        playSfx: false);
                }
            }
        }
        finally
        {
            // ===== 必归位守卫：若下一张牌已接管本体动画（非本牌 / 非 Idle），绝不误切 Idle、误改其位置 =====
            if (visuals != null && GodotObject.IsInstanceValid(visuals))
            {
                bool combatStillRunning = CombatManager.Instance.IsInProgress && !CombatManager.Instance.IsOverOrEnding;
                if (!combatStillRunning)
                {
                    visuals.ResetVisualPositionImmediate();
                }
                else if (IsBodyAnimationStillOwnedOrIdle(visuals))
                {
                    visuals.RestoreVisualPosition(0.16f);
                    await Cmd.CustomScaledWait(0.10f, 0.12f);
                }
            }
        }
    }

    /// <summary>本体动画是否仍为苍白之爪自身动作或已自然结束回到 Idle（避免误改下一张牌接管后的动画/位移）。</summary>
    private static bool IsBodyAnimationStillOwnedOrIdle(HornetCreatureVisuals visuals)
    {
        AnimatedSprite2D? body = visuals.BodySprite;
        if (body == null || !GodotObject.IsInstanceValid(body))
        {
            return true;
        }

        string current = body.Animation.ToString();
        return string.Equals(current, AnimName, StringComparison.Ordinal)
               || string.Equals(current, IdleAnimName, StringComparison.Ordinal);
    }

    /// <summary>确定性选取当前生命最低的存活敌人：同血量时按 <c>HittableEnemies</c> 场上顺序保留先遇到者。</summary>
    private static Creature? FindLowestHpEnemy(ICombatState combatState)
    {
        Creature? lowest = null;
        IReadOnlyList<Creature> enemies = combatState.HittableEnemies;
        if (enemies == null)
        {
            return null;
        }

        foreach (Creature enemy in enemies)
        {
            if (enemy == null || enemy.IsDead || enemy.CurrentHp <= 0)
            {
                continue;
            }

            if (lowest == null || enemy.CurrentHp < lowest.CurrentHp)
            {
                lowest = enemy;
            }
        }

        return lowest;
    }

    private static string CastSilkFrame(int index) =>
        SilksongAssetPaths.SpellVfxFrame("pale_nails/cast_silk", "cast_silk", index);

    private static string AppearFrame(int index) =>
        index <= 6 ? SilksongAssetPaths.SpellVfxFrame("pale_nails/blade", "blade", index) : string.Empty;

    private static string HoverFrame(int index) =>
        index < 5 ? SilksongAssetPaths.SpellVfxFrame("pale_nails/blade", "blade", 7 + index) : string.Empty;

    private static string FlyFrame(int index) =>
        index == 0 ? SilksongAssetPaths.SpellVfxFrame("pale_nails/blade", "blade", 12) : string.Empty;

    private static string ImpactFrame(int index) =>
        SilksongAssetPaths.SpellVfxFrame("pale_nails/impact", "impact", index);

    private static string SlashImpact2Frame(int index) =>
        SilksongAssetPaths.SpellVfxFrame("pale_nails/slash_impact2", "slash_impact2", index);

    private static string ZapAppearFrame(int index) =>
        index < 14 ? SilksongAssetPaths.ZapVfxFile($"pale_nails_zap/appear_{index:00}.png") : string.Empty;

    private static string ZapIdleFrame(int index) =>
        index < 22 ? SilksongAssetPaths.ZapVfxFile($"pale_nails_zap/idle_{index:00}.png") : string.Empty;

    private static string ZapFireFrame(int index) =>
        index == 0 ? SilksongAssetPaths.ZapVfxFile("pale_nails_zap/fire_00.png") : string.Empty;

    private static string ZapBurstFrame(int index) =>
        index < 5 ? SilksongAssetPaths.ZapVfxFrame("pale_nails_zap_burst", index) : string.Empty;

    protected override void OnUpgrade()
    {
        base.DynamicVars.Damage.UpgradeValueBy(2m);
        // 灵爪道数由 ModeAwarePaleNailsHitsVar 按模式与 IsUpgraded 动态推导（高上限 4→5，标准固定 3）。
    }
}
