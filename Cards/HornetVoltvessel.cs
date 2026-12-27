using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using SilksongMod.Vfx;

using SilksongMod.Powers;
namespace SilksongMod.Cards;

/// <summary>
/// 红色工具「电枢球」：稀有，2 费 / 弹药 1（升级不加弹药），攻击 / 全体；
/// 从当前存活敌人中不放回随机选取至多 1(2) 名目标（确定性 RNG <c>RunState.Rng.CombatTargets.NextItem</c>），
/// 各造成 20 点【强制真实伤害】（<see cref="HornetTrueDamageRules.DealForcedTrueDamageAsync"/>）；
/// 【伏特丝】联动预留：若当前激活纹章蓝槽已织入 ModelId 为 <see cref="VoltFilamentModelId"/> 的卡牌且灵丝 ≥ 1，
/// 则额外消耗 1 点灵丝，并使每目标伤害提升为 30 点（1.5 倍）。
/// 原版表现（流星锤形态）：ToolThrow Q / Alt Q（40 FPS）→ 0.05s 高抛物线抛出高速自转 lightning_bola（20 FPS，0.30s）→
/// 0.35s 抵达播 tool_voltvessel_antic.ogg + Additive lightning_antic_ring 急速收缩 0.18s →
/// 0.53s 播 tool_voltvessel.ogg + Additive 球形紫电核心 sphere.png 与多角度闪烁电弧 arc_0/arc_1 并结算真实伤害。
/// </summary>
public sealed class HornetVoltvessel : HornetRedToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_voltvessel";
    private const string TargetsVarName = "Targets";
    private const string BoostedDamageVarName = "BoostedDamage";
    private const decimal BaseDamage = 20m;
    private const decimal BoostedDamage = 30m;
    private const int BaseTargets = 1;
    private const int SilkCostForBoost = 1;

    /// <summary>ToolThrow Q / Alt Q 第 2 帧 0.05s 出手抛出流星锤。</summary>
    private const float LaunchDelay = 0.05f;

    /// <summary>流星锤高抛物线飞行时长 0.30s（0.05s → 0.35s 抵达）。</summary>
    private const float BolaTravelDuration = 0.30f;

    /// <summary>落地聚电环急速收缩 0.18s（0.35s → 0.53s 引爆）。</summary>
    private const float AnticRingDuration = 0.18f;

    /// <summary>【伏特丝】预留 ModelId（供 Phase 4 蓝卡正式接入）。</summary>
    public const string VoltFilamentModelId = "SILKSONG_MOD_CARD_HORNET_VOLT_FILAMENT";

    public HornetVoltvessel()
        : base(2, CardType.Attack, CardRarity.Rare, TargetType.AllEnemies, AssetEntry)
    {
    }

    protected override int BaseAmmo => 1;

    protected override int UpgradeAmmoDelta => 0;

    protected override IEnumerable<IHoverTip> ExtraRedToolHoverTips =>
        HornetHoverTips.Combine(
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HoverTipFactory.FromKeyword(SilkKeywords.ForcedTrueDamageKeyword),
            HoverTipFactory.FromPower<HornetVoltFilamentPower>());

    protected override IEnumerable<DynamicVar> RedToolVars =>
    [
        new DamageVar(BaseDamage, ValueProp.Unblockable | ValueProp.Unpowered),
        new DynamicVar(TargetsVarName, BaseTargets),
        new DynamicVar(BoostedDamageVarName, BoostedDamage)
    ];

    protected override async Task OnPlayRedToolAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var owner = base.Owner;
        ICombatState? combatState = base.CombatState;
        if (owner == null || combatState == null)
        {
            return;
        }

        // 流星锤形态为徒手甩出：常规投掷本体动作 ToolThrow Q / ToolThrowAlt Q（8 帧 @40 FPS，第 2 帧 0.05s 出手）。
        HornetCreatureVisuals.TryPlayForCreature(
            owner.Creature,
            NextRegularToolThrowAnimName(),
            vfxName: null,
            sfxPath: null,
            fps: ToolThrowFps);

        // 确定性不放回随机选取至多 Targets 名存活敌人。
        var rng = owner.RunState.Rng.CombatTargets;
        List<Creature> candidates = SnapshotAliveEnemies(combatState);
        int targetCount = System.Math.Min(base.DynamicVars[TargetsVarName].IntValue, candidates.Count);
        List<Creature> chosen = [];
        for (int i = 0; i < targetCount; i++)
        {
            Creature? picked = rng.NextItem(candidates);
            if (picked == null)
            {
                break;
            }

            chosen.Add(picked);
            candidates.Remove(picked);
        }

        if (chosen.Count == 0)
        {
            return;
        }

        // 【伏特丝】预留联动：蓝槽织入且灵丝 >= 1 时自动消耗 1 点灵丝，伤害提升为 30。
        bool boosted = false;
        bool filamentWoven = HornetCrestRules.IsModelWovenInColor(
            owner,
            HornetSlotColor.Blue,
            VoltFilamentModelId);
        if (filamentWoven && SilkResource.GetSilk(owner) >= SilkCostForBoost)
        {
            boosted = await SilkResource.SpendSilk(owner, SilkCostForBoost, this);
        }

        decimal damage = boosted
            ? base.DynamicVars[BoostedDamageVarName].BaseValue
            : base.DynamicVars.Damage.BaseValue;

        // 0.05s 出手：向每名选定目标高抛物线投出高速自转的双球流星锤（flight 0.30s）。
        await WaitToolTimingAsync(LaunchDelay);
        Vector2? originOpt = GetToolCastOrigin(owner.Creature);
        List<Vector2> targetPositions = [];
        foreach (Creature target in chosen)
        {
            Vector2? center = HornetCombatVfx.GetCreatureCenter(target);
            if (!center.HasValue)
            {
                continue;
            }

            targetPositions.Add(center.Value);
            Vector2 launchPos = originOpt ?? center.Value;
            HornetCombatVfx.PlayToolVoltvesselBola(launchPos, center.Value, BolaTravelDuration, boosted);
        }

        // 0.35s 抵达目标：tool_voltvessel_antic.ogg（lightning_antic）+ Additive 聚电环急速收缩 0.18s。
        await WaitToolTimingAsync(BolaTravelDuration);
        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolVoltvesselAnticSfx);
        foreach (Vector2 targetPos in targetPositions)
        {
            HornetCombatVfx.PlayToolVoltvesselAnticRing(targetPos, boosted);
        }

        // 0.53s 紫电风暴引爆：tool_voltvessel.ogg（projectile_zap_burst）+ Additive 球形紫电核心与多角度电弧 + 结算真实伤害。
        await WaitToolTimingAsync(AnticRingDuration);
        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolVoltvesselSfx);
        foreach (Vector2 targetPos in targetPositions)
        {
            HornetCombatVfx.PlayToolVoltvesselBurst(targetPos, boosted);
        }

        foreach (Creature target in chosen)
        {
            if (target.IsDead || owner.Creature.IsDead)
            {
                continue;
            }

            await HornetTrueDamageRules.DealForcedTrueDamageAsync(
                choiceContext,
                target,
                damage,
                owner.Creature,
                this);
        }
    }

    protected override void OnUpgradeRedTool()
    {
        base.DynamicVars[TargetsVarName].UpgradeValueBy(1m);
    }
}
