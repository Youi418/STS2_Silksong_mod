using Godot;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using SilksongMod.Vfx;

using MegaCrit.Sts2.Core.HoverTips;
namespace SilksongMod.Cards;

/// <summary>
/// 远航者纹章「蓄力斩」形态（罕见；非池代表形态，不进常规奖励/商店/随机生成/变形池，仅由切纹章替换或展示对齐生成，池权重严格 1×）：
/// 3 费，攻击，全体敌人目标，保留降费 1 次，无【织针】；
/// 0.09s 冲至敌群前方 → charge_seafarer_slash（18 FPS）蓄势 → 约 0.12s 刺出瞬间敌人身上爆发超大海蓝破甲撕裂斩波
/// → 对全体敌人造成 5(7) 点普通伤害 × 4 次，并独立产丝 +1；保留每留 1 回合 -1 费、打出重置 3 费与全蓄力斩联动白名单。
/// </summary>
public sealed class HornetSeafarerChargeSlash : HornetCrestChargeSlashCard
{
    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            HornetHoverTips.Bind());

    private const string AssetEntry = "silksong_mod_card_hornet_seafarer_charge_slash";
    private const string SilkVar = "Silk";

    internal const string ChargeAnimName = "charge_seafarer_slash";
    internal const float ChargeBodyFps = 18f;
    internal const float VfxFrameDuration = 0.075f;
    private const float LungeDuration = 0.09f;
    private const float ThrustDelayNormal = 0.12f;
    private const float HitDelayNormal = 0.05f;
    private const float PostHitWaitNormal = 0.20f;
    private const float VfxScale = 1.60f;

    public HornetSeafarerChargeSlash()
        : base(AssetEntry, TargetType.AllEnemies)
    {
    }

    /// <summary>标准模式单体 18(25) 强制真伤；高上限模式全体 5(7)×4 普通伤害。</summary>
    public override TargetType TargetType => SilksongModSettings.HighCeilingMode ? TargetType.AllEnemies : TargetType.AnyEnemy;

    protected override IEnumerable<CardKeyword> ExtraCanonicalKeywords =>
        SilksongModSettings.HighCeilingMode
            ? []
            : [SilkKeywords.ForcedTrueDamageKeyword];

    public override bool TryModifyKeywordsInCombat(CardModel card, ISet<CardKeyword> keywords)
    {
        if (!ReferenceEquals(card, this) || !card.IsMutable)
        {
            return false;
        }

        if (SilksongModSettings.HighCeilingMode)
        {
            return keywords.Remove(SilkKeywords.ForcedTrueDamageKeyword);
        }

        return keywords.Add(SilkKeywords.ForcedTrueDamageKeyword);
    }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new SeafarerChargeSlashDamageVar(),
        new DynamicVar(SilkVar, 1m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        bool high = SilksongModSettings.HighCeilingMode;
        decimal damage = high ? (base.IsUpgraded ? 7m : 5m) : (base.IsUpgraded ? 25m : 18m);
        await PerformSeafarerChargeSlashAsync(choiceContext, cardPlay, damage, high);

        if (base.Owner == null)
        {
            return;
        }

        await SilkResource.GainSilk(base.Owner, (int)base.DynamicVars[SilkVar].BaseValue, this);
    }

    private async Task PerformSeafarerChargeSlashAsync(
        PlayerChoiceContext choiceContext,
        CardPlay cardPlay,
        decimal damage,
        bool high)
    {
        Creature? ownerCreature = base.Owner?.Creature;
        HornetCreatureVisuals? visuals = HornetCreatureVisuals.TryGetForCreature(ownerCreature);
        Vector2? playerCenter = HornetCombatVfx.GetCreatureCenter(ownerCreature);
        ICombatState? combatState = base.CombatState;
        List<Vector2> enemyCenters = high
            ? SnapshotAliveEnemyCenters(combatState, ownerCreature)
            : SnapshotTargetEnemyCenter(cardPlay.Target);
        Vector2? targetCenter = enemyCenters.Count > 0
            ? enemyCenters[0]
            : (high ? HornetCombatVfx.GetEnemySideCenter(combatState) : HornetCombatVfx.GetCreatureCenter(cardPlay.Target));
        if (!high && !targetCenter.HasValue)
        {
            return;
        }

        try
        {
            // 0.09s 极快前冲到位。
            HornetCrestAttackCard.TryLungeToTarget(visuals, playerCenter, targetCenter, LungeDuration);
            await WaitForAsync(LungeDuration);

            // 到位瞬间播放蓄势→刺出动作（18 FPS）+ 专属音效。
            PlayChargeBody(ownerCreature, ChargeAnimName, ChargeBodyFps, SilksongAssetPaths.ChargeSeafarerSfx);

            // 约 0.12s 蓄势完毕刺出瞬间，敌人身上爆发超大海蓝破甲撕裂斩波。
            await WaitForAsync(ThrustDelayNormal);
            if (high)
            {
                enemyCenters = SnapshotAliveEnemyCenters(combatState, ownerCreature);
            }

            if (enemyCenters.Count == 0 && targetCenter.HasValue)
            {
                enemyCenters.Add(targetCenter.Value);
            }

            for (int i = 0; i < enemyCenters.Count; i++)
            {
                HornetCombatVfx.PlayCrestSlashOnTarget(
                    enemyCenters[i],
                    "charge_seafarer_vfx",
                    scale: VfxScale,
                    frameDuration: VfxFrameDuration);
            }

            // 结算伤害：高上限全体 5(7)×4 普通伤害；标准单体 18(25) 强制真伤。
            await WaitForAsync(HitDelayNormal);
            if (high)
            {
                await HornetCrestAttackCard.DealCrestAttackDamageAsync(
                    this,
                    choiceContext,
                    cardPlay,
                    damage,
                    hitCount: 4,
                    forcedTrueDamage: false,
                    slashVfxName: "charge_seafarer_vfx",
                    allEnemies: true);
            }
            else
            {
                await HornetCrestAttackCard.DealCrestAttackDamageAsync(
                    this,
                    choiceContext,
                    cardPlay,
                    damage,
                    forcedTrueDamage: true,
                    slashVfxName: "charge_seafarer_vfx");
            }

            await WaitForAsync(PostHitWaitNormal);
        }
        finally
        {
            await HornetCrestAttackCard.RestoreVisualsAfterAttackAsync(visuals);
        }
    }

    private static List<Vector2> SnapshotTargetEnemyCenter(Creature? target)
    {
        List<Vector2> centers = [];
        if (target == null || target.IsDead)
        {
            return centers;
        }

        Vector2? center = HornetCombatVfx.GetCreatureCenter(target);
        if (center.HasValue)
        {
            centers.Add(center.Value);
        }

        return centers;
    }

    private static List<Vector2> SnapshotAliveEnemyCenters(ICombatState? combatState, Creature? ownerCreature)
    {
        List<Vector2> centers = [];
        IReadOnlyList<Creature>? enemies = combatState?.HittableEnemies;
        if (enemies == null || ownerCreature == null)
        {
            return centers;
        }

        for (int i = 0; i < enemies.Count; i++)
        {
            Creature? enemy = enemies[i];
            if (enemy == null || enemy.IsDead || enemy.Side == ownerCreature.Side)
            {
                continue;
            }

            Vector2? center = HornetCombatVfx.GetCreatureCenter(enemy);
            if (center.HasValue)
            {
                centers.Add(center.Value);
            }
        }

        return centers;
    }

    protected override void OnUpgrade()
    {
        // 标准 18→25 / 高上限 5→7 由 SeafarerChargeSlashDamageVar 按 IsUpgraded 动态推导。
    }
}

/// <summary>远航者蓄力斩双模式伤害变量：标准 18(25) 强制真伤；高上限 5(7) 普通伤害 ×4。</summary>
internal sealed class SeafarerChargeSlashDamageVar : DamageVar
{
    public SeafarerChargeSlashDamageVar()
        : base("Damage", 18m, ValueProp.Move)
    {
    }

    public override void UpdateCardPreview(CardModel card, CardPreviewMode previewMode, Creature? target, bool runGlobalHooks)
    {
        bool high = SilksongModSettings.HighCeilingMode;
        bool actualUp = card.IsUpgraded;
        bool previewUp = previewMode == CardPreviewMode.Upgrade;
        decimal standardActual = actualUp ? 25m : 18m;
        decimal highActual = actualUp ? 7m : 5m;
        decimal actual = high ? highActual : standardActual;
        decimal shown = previewUp ? (high ? 7m : 25m) : actual;
        BaseValue = actual;
        EnchantedValue = actual;
        PreviewValue = shown;
    }
}
