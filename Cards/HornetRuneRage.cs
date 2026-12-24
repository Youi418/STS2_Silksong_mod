using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Characters;
using SilksongMod.Powers;
using SilksongMod.Vfx;

namespace SilksongMod.Cards;

/// <summary>
/// 白卡「符文之怒」（Rune Rage）：1 费 / 4 灵丝，稀有攻击；
/// 循环 Runes 次，用游戏确定性 RNG（<c>Owner.RunState.Rng.CombatTargets</c>）随机挑选存活敌人，
/// 每名目标刻下 1 枚【燃烧符文】（每枚引爆伤害固定 8，于你的下回合开始或目标受到灵丝技能伤害时引爆；
/// 升级仅增加符文枚数 3 → 4）。
/// 演出：浮空抱胸蓄力 rune_rage（11 帧 / 16 fps）+ 身周缠丝 cast_thread + 声纳扩散光环 glow_ring / sonar_ring
/// （PlayExpandingRing 缩放扩散并淡出）+ 目标聚焦环 focus_ring + 常驻织者符文标记 rune_mark（scale 0.42）。
/// </summary>
public sealed class HornetRuneRage : HornetSilkSkillCard
{
    public const string AnimName = "rune_rage";
    private const string RunesVar = "Runes";
    private const string RuneDamageVar = "RuneDamage";

    private const float CastThreadFps = 18f;
    private const float SonarRingFps = 18f;
    private const float FocusRingFps = 18f;
    private const float RuneMarkFps = 12f;
    private const float RuneMarkScale = 0.42f;
    private const float RingStartScale = 0.35f;
    private const float RingEndScale = 1.95f;
    private const float RingDuration = 0.38f;

    public HornetRuneRage()
        : base(1, CardType.Attack, CardRarity.Uncommon, TargetType.AllEnemies, "silksong_mod_card_hornet_rune_rage")
    {
    }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DynamicVar(RunesVar, 3m),
        new DynamicVar(RuneDamageVar, 8m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ICombatState? combatState = base.CombatState;
        if (base.Owner == null || combatState == null)
        {
            return;
        }

        // 1. 大黄蜂本体播放完整浮空抱胸蓄力动作 rune_rage（11 帧 / 16 fps）+ 音效 rune_rage.ogg。
        HornetCreatureVisuals.TryPlayForCreature(
            base.Owner.Creature,
            AnimName,
            vfxName: null,
            sfxPath: SilksongAssetPaths.RuneRageSfx,
            fps: 16f);

        bool voltActive = HornetVoltFilamentPower.IsActiveFor(base.Owner.Creature);
        Vector2? ownerCenter = HornetCombatVfx.GetCreatureCenter(base.Owner.Creature);
        if (ownerCenter.HasValue)
        {
            // 2. 大黄蜂中心播放身周缠丝（8 帧 / 18 fps）。
            if (HornetCombatVfx.HasFrames(CastThreadFrame))
            {
                HornetCombatVfx.PlayAtPosition(
                    ownerCenter.Value,
                    CastThreadFrame,
                    fps: CastThreadFps,
                    scale: 1f,
                    rotationRadians: 0f,
                    loops: 1);
            }

            if (voltActive && HornetCombatVfx.HasFrames(ZapRuneFrame))
            {
                // 伏特丝：符文刻画时以 Additive 叠播紫电符文环（rune_rage_zap，8 帧 @20 FPS）。
                HornetCombatVfx.PlayAtPosition(
                    ownerCenter.Value,
                    ZapRuneFrame,
                    fps: 20f,
                    scale: 1f,
                    rotationRadians: 0f,
                    loops: 1,
                    additive: true);
            }

            // 3. 爆发瞬间：声纳扩散光环 glow_ring（单帧 Tween 缩放 + 淡出）与 sonar_ring（6 帧 / 18 fps 同步向外缩放）。
            if (HornetCombatVfx.HasFrames(GlowRingFrame))
            {
                HornetCombatVfx.PlayExpandingRing(
                    ownerCenter.Value,
                    GlowRingFrame,
                    startScale: RingStartScale,
                    endScale: RingEndScale,
                    duration: RingDuration,
                    startAlpha: 1f,
                    fps: SonarRingFps);
            }

            if (HornetCombatVfx.HasFrames(SonarRingFrame))
            {
                HornetCombatVfx.PlayExpandingRing(
                    ownerCenter.Value,
                    SonarRingFrame,
                    startScale: RingStartScale,
                    endScale: RingEndScale,
                    duration: RingDuration,
                    startAlpha: 1f,
                    fps: SonarRingFps);
            }
        }

        if (voltActive)
        {
            HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolVoltRuneSfx);
        }

        int runes = base.DynamicVars[RunesVar].IntValue;
        decimal runeDamage = base.DynamicVars[RuneDamageVar].BaseValue;

        // 4. 确定性随机（联机同步安全）：仅使用游戏内置 RunState.Rng.CombatTargets。
        for (int i = 0; i < runes; i++)
        {
            IReadOnlyList<Creature> enemies = combatState.HittableEnemies;
            if (enemies == null || enemies.Count == 0)
            {
                break;
            }

            Creature? target = base.Owner.RunState.Rng.CombatTargets.NextItem(enemies);
            if (target == null || target.IsDead)
            {
                continue;
            }

            // 目标中心聚焦环（4 帧 / 18 fps）。
            if (HornetCombatVfx.HasFrames(FocusRingFrame))
            {
                Vector2? targetCenter = HornetCombatVfx.GetCreatureCenter(target);
                if (targetCenter.HasValue)
                {
                    HornetCombatVfx.PlayAtPosition(
                        targetCenter.Value,
                        FocusRingFrame,
                        fps: FocusRingFps,
                        scale: 1f,
                        rotationRadians: 0f,
                        loops: 1);
                }
            }

            bool applied = await HornetBurningRunePower.ApplyRuneAsync(
                choiceContext,
                target,
                runeDamage,
                base.Owner.Creature,
                this);

            // 成功施加后挂载常驻发光织者符文标记（rune_mark 6 帧 / 12 fps / scale 0.42）。
            if (applied && !target.IsDead && HornetCombatVfx.HasFrames(RuneMarkFrame))
            {
                HornetCombatVfx.AttachPersistentMarker(
                    target,
                    HornetBurningRunePower.RuneMarkerKey,
                    RuneMarkFrame,
                    fps: RuneMarkFps,
                    scale: RuneMarkScale);
            }
        }
    }

    private static string CastThreadFrame(int index) =>
        SilksongAssetPaths.SpellVfxFrame("rune_rage/cast_thread", "cast_thread", index);

    private static string GlowRingFrame(int index) =>
        index == 0 ? SilksongAssetPaths.SpellVfxFrame("rune_rage/glow_ring", "glow_ring", 0) : string.Empty;

    private static string SonarRingFrame(int index) =>
        SilksongAssetPaths.SpellVfxFrame("rune_rage/sonar_ring", "sonar_ring", index);

    private static string FocusRingFrame(int index) =>
        SilksongAssetPaths.SpellVfxFrame("rune_rage/focus_ring", "focus_ring", index);

    private static string RuneMarkFrame(int index) =>
        SilksongAssetPaths.SpellVfxFrame("rune_rage/rune_mark", "rune_mark", index);

    private static string ZapRuneFrame(int index) =>
        index < 8 ? SilksongAssetPaths.ZapVfxFrame("rune_rage_zap", index) : string.Empty;

    protected override void OnUpgrade()
    {
        // 升级仅增加符文枚数 3 → 4；每枚引爆伤害固定保持 8 点。
        base.DynamicVars[RunesVar].UpgradeValueBy(1m);
    }
}
