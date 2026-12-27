using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Characters;
using SilksongMod.Vfx;

namespace SilksongMod.Cards;

/// <summary>
/// 红色工具「曲镰」：罕见，1 费 / 弹药 2(3)，攻击 / 全体；
/// 先快照场上存活敌人数，对全体存活敌人造成 5(7) 点伤害；
/// 随后回旋再扫一次全体，造成 5(7) + 场上存活敌人数 × 3(4) 点伤害
/// （第二段人数按打出瞬间快照计算；两段均 FromCard(this, cardPlay) 并禁用默认攻击动画，
/// 不吃力量且各自独立触发花芯囊中毒）。
/// 原版表现：ToolThrow Q / Alt Q → throw_effect + tool_curvesickle.ogg + 上扬回旋曲线 ToolBoomerang。
/// </summary>
public sealed class HornetCurvesickle : HornetRedToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_curvesickle";
    private const string PerEnemyVar = "PerEnemy";

    public HornetCurvesickle()
        : base(1, CardType.Attack, CardRarity.Uncommon, TargetType.AllEnemies, AssetEntry)
    {
    }

    protected override int BaseAmmo => 2;

    protected override IEnumerable<DynamicVar> RedToolVars =>
    [
        new DamageVar(5m, ValueProp.Move),
        new DynamicVar(PerEnemyVar, 3m)
    ];

    protected override async Task OnPlayRedToolAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var owner = base.Owner;
        ICombatState? combatState = base.CombatState;
        if (owner?.Creature == null || combatState == null)
        {
            return;
        }

        // 按打出瞬间快照场上存活敌人数，防止第 1 段击杀小怪削弱第 2 段加成。
        int enemyCount = SnapshotAliveEnemies(combatState).Count;

        HornetCreatureVisuals.TryPlayForCreature(
            owner.Creature,
            NextRegularToolThrowAnimName(),
            vfxName: null,
            sfxPath: null,
            fps: ToolThrowFps);

        Vector2? originOpt = GetToolCastOrigin(owner.Creature);
        Vector2? targetOpt = HornetCombatVfx.GetEnemySideCenter(combatState);
        if (!targetOpt.HasValue)
        {
            List<Creature> initialAlive = SnapshotAliveEnemies(combatState);
            if (initialAlive.Count > 0)
            {
                targetOpt = HornetCombatVfx.GetCreatureCenter(initialAlive[0]);
            }
        }

        decimal baseDamage = base.DynamicVars.Damage.BaseValue;
        decimal perEnemyDamage = base.DynamicVars[PerEnemyVar].BaseValue;

        await WaitToolTimingAsync(0.05f);
        if (originOpt.HasValue)
        {
            HornetCombatVfx.PlayToolThrowEffect(originOpt.Value, scale: 0.9f);
        }

        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolCurvesickleSfx);
        if (originOpt.HasValue && targetOpt.HasValue)
        {
            HornetCombatVfx.PlayToolCurveClawBoomerang(
                originOpt.Value,
                targetOpt.Value,
                upgraded: true,
                curveDuration: 0.80f,
                scale: 1.30f);
        }

        // 第 1 段（去程横扫）：全体基础伤害 5(7)。
        await WaitToolTimingAsync(0.40f);
        await DealCurveSickleAllEnemiesAsync(choiceContext, cardPlay, combatState, baseDamage);

        // 第 2 段（回旋再扫）：全体 5(7) + 快照敌人数 × 3(4)。
        await WaitToolTimingAsync(0.22f);
        if (!owner.Creature.IsDead && !CombatManager.Instance.IsOverOrEnding)
        {
            decimal secondDamage = baseDamage + enemyCount * perEnemyDamage;
            await DealCurveSickleAllEnemiesAsync(choiceContext, cardPlay, combatState, secondDamage);
        }

        await WaitToolTimingAsync(0.18f);
    }

    private async Task DealCurveSickleAllEnemiesAsync(
        PlayerChoiceContext choiceContext,
        CardPlay cardPlay,
        ICombatState combatState,
        decimal damage)
    {
        if (damage <= 0m || SnapshotAliveEnemies(combatState).Count == 0)
        {
            return;
        }

        await DamageCmd.Attack(damage)
            .FromCard(this, cardPlay)
            .WithNoAttackerAnim()
            .TargetingAllOpponents(combatState)
            .Execute(choiceContext);
    }

    protected override void OnUpgradeRedTool()
    {
        base.DynamicVars.Damage.UpgradeValueBy(2m);
        base.DynamicVars[PerEnemyVar].UpgradeValueBy(1m);
    }
}
