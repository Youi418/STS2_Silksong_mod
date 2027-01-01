using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Assets;
using SilksongMod.Characters;
using SilksongMod.Powers;
using SilksongMod.Vfx;

using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models.Powers;
using SilksongMod.Mechanics;
namespace SilksongMod.Cards;

/// <summary>
/// 白卡「符文之怒」（Rune Rage）：1 费 / 4 灵丝，罕见技能（不触发荆棘、可联动锯齿环），降费/增伤走统一灵丝技能体系。
/// 尝试在随机存活敌人身上刻下共 4(5) 枚【燃烧符文】：施放瞬间按存活敌人数决定单枚命中率
/// （1 敌 50% / 2 敌 70% / 3 敌 85% / ≥4 敌 100%），逐枚用确定性 RNG（<c>RunState.Rng.CombatCardSelection</c>）
/// 独立判定命中并选目标；命中后刻下 1 枚（每枚引爆 7 点伤害、施加 1 层【虚弱】），未命中播放短促淡化微光空放反馈。
/// 若持有【伏特丝】且至少刻中 1 枚，施放瞬间随机选 1 名已刻符文的存活敌人追加 1 次 5 点伤害（全空放不触发）。
/// 演出：浮空抱胸蓄力 rune_rage + 身周缠丝 cast_thread + 声纳扩散光环 glow_ring / sonar_ring + 目标聚焦环 focus_ring
/// + 常驻织者符文标记 rune_mark。
/// </summary>
public sealed class HornetRuneRage : HornetSilkSkillCard
{
    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            HoverTipFactory.FromPower<HornetBurningRunePower>(),
            HoverTipFactory.FromPower<WeakPower>());

    public const string AnimName = "rune_rage";
    private const string RunesVar = "Runes";
    private const string RuneDamageVar = "RuneDamage";
    private const string WeakVar = "Weak";

    private const float CastThreadFps = 18f;
    private const float SonarRingFps = 18f;
    private const float FocusRingFps = 18f;
    private const float RuneMarkFps = 12f;
    private const float RuneMarkScale = 0.42f;
    private const float RingStartScale = 0.35f;
    private const float RingEndScale = 1.95f;
    private const float RingDuration = 0.38f;
    private const decimal BaseRuneDamage = 10m;
    private const decimal UpgradedRuneDamageDelta = 3m;
    private const int BaseWeakPerRune = 1;

    public HornetRuneRage()
        : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.AllEnemies, "silksong_mod_card_hornet_rune_rage")
    {
    }

    protected override bool ModeDependentForcedTrueDamageKeyword => true;

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
        SilksongModSettings.HighCeilingMode
            ? [SilkKeywords.ForcedTrueDamageKeyword]
            : [];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DynamicVar(RunesVar, 4m),
        new ModeAwareRuneDamageVar(RuneDamageVar),
        new DynamicVar(WeakVar, BaseWeakPerRune)
    ];

    /// <summary>每枚燃烧符文引爆伤害：标准固定 7；高上限 10(13)。</summary>
    private sealed class ModeAwareRuneDamageVar : DynamicVar
    {
        public ModeAwareRuneDamageVar(string name)
            : base(name, 7m)
        {
        }

        public override void UpdateCardPreview(CardModel card, CardPreviewMode previewMode, Creature? target, bool runGlobalHooks)
        {
            bool high = SilksongModSettings.HighCeilingMode;
            bool actualUp = card.IsUpgraded;
            bool previewUp = previewMode == CardPreviewMode.Upgrade;
            BaseValue = high ? (actualUp ? 13m : 10m) : 7m;
            PreviewValue = high ? (previewUp ? 13m : (actualUp ? 13m : 10m)) : 7m;
        }
    }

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

            // 3. 爆发瞬间：声纳扩散光环 glow_ring 与 sonar_ring。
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

        // 4. 施放瞬间统计存活敌人并确定单枚符文命中率。
        List<Creature> aliveEnemies = [];
        IReadOnlyList<Creature>? hittable = combatState.HittableEnemies;
        if (hittable != null)
        {
            for (int i = 0; i < hittable.Count; i++)
            {
                Creature? enemy = hittable[i];
                if (enemy != null && !enemy.IsDead && enemy.Side != base.Owner.Creature.Side)
                {
                    aliveEnemies.Add(enemy);
                }
            }
        }

        if (aliveEnemies.Count == 0)
        {
            return;
        }

        int runes = base.DynamicVars[RunesVar].IntValue;
        decimal runeDamage = SilksongModSettings.HighCeilingMode ? (base.IsUpgraded ? 13m : 10m) : 7m;
        int weakPerRune = base.DynamicVars[WeakVar].IntValue;
        int aliveCount = aliveEnemies.Count;
        float hitChance = aliveCount <= 1
            ? 0.50f
            : aliveCount == 2
                ? 0.70f
                : aliveCount == 3
                    ? 0.85f
                    : 1.00f;

        // 确定性 RNG（联机同步安全）：RunState.Rng.CombatCardSelection。
        var rng = base.Owner.RunState.Rng.CombatCardSelection;
        List<Creature> hitTargets = [];

        for (int i = 0; i < runes; i++)
        {
            bool hit = rng.NextFloat() < hitChance;
            if (!hit)
            {
                PlayRuneMissFeedback(combatState, aliveEnemies);
                continue;
            }

            Creature? target = rng.NextItem(aliveEnemies);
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
                weakPerRune,
                base.Owner.Creature,
                this);

            // 成功施加后挂载常驻发光织者符文标记（rune_mark 6 帧 / 12 fps / scale 0.42）。
            if (applied && !target.IsDead)
            {
                if (!ContainsReference(hitTargets, target))
                {
                    hitTargets.Add(target);
                }

                if (HornetCombatVfx.HasFrames(RuneMarkFrame))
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

        // 5. 伏特丝追加伤害：仅当至少刻中 1 枚时，于施放瞬间随机选 1 名已刻符文的存活敌人追加 1 次 5 点伤害。
        if (voltActive && hitTargets.Count > 0 && base.Owner.Creature != null && !base.Owner.Creature.IsDead)
        {
            Creature? voltTarget = rng.NextItem(hitTargets);
            if (voltTarget != null && !voltTarget.IsDead)
            {
                await HornetVoltFilamentPower.ApplyBonusDamageAsync(
                    choiceContext,
                    base.Owner.Creature,
                    new List<Creature> { voltTarget },
                    1,
                    playSfx: true,
                    sfxPath: SilksongAssetPaths.ToolVoltRuneSfx);
            }
        }
    }

    private static void PlayRuneMissFeedback(ICombatState combatState, List<Creature> aliveEnemies)
    {
        Vector2? areaCenter = HornetCombatVfx.GetEnemySideCenter(combatState);
        if (!areaCenter.HasValue && aliveEnemies.Count > 0)
        {
            areaCenter = HornetCombatVfx.GetCreatureCenter(aliveEnemies[0]);
        }

        if (!areaCenter.HasValue || !HornetCombatVfx.HasFrames(FocusRingFrame))
        {
            return;
        }

        // 空放：敌方区域短促淡化微光反馈，不挂常驻符文标记、不施加 Power。
        HornetCombatVfx.PlayAtPositionHoldFade(
            areaCenter.Value,
            FocusRingFrame,
            fps: FocusRingFps,
            scale: 0.72f,
            holdSeconds: 0.02f,
            fadeSeconds: 0.12f);
    }

    private static bool ContainsReference(List<Creature> list, Creature target)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (ReferenceEquals(list[i], target))
            {
                return true;
            }
        }

        return false;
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
        // 升级：符文枚数 4 → 5；高上限模式每枚伤害 10 → 13 由 ModeAwareRuneDamageVar 动态推导。
        base.DynamicVars[RunesVar].UpgradeValueBy(1m);
    }
}
