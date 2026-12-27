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
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using SilksongMod.Powers;
using SilksongMod.Vfx;

using MegaCrit.Sts2.Core.HoverTips;
namespace SilksongMod.Cards;

/// <summary>
/// 女巫纹章「蓄力斩」形态（罕见；非池代表形态，不进常规奖励/商店/随机生成/变形池，仅由切纹章替换或展示对齐生成，池权重严格 1×）：
/// 3 费，攻击，<b>全体目标（<see cref="TargetType.AllEnemies"/>）</b>，保留降费 1 次，无【织针】；
/// 0.09s 冲至敌阵中心前方 → charge_witch_slash（25 FPS）+ 环形亮白大旋风藤斩 → 约 0.22s 接 charge_witch_loop 与反向第二圈
/// → 对全体敌人造成 3(4) 点伤害 6 次，随后对全体存活敌人施加 3(4) 层【扭曲根须】，并独立产丝 +1。
/// </summary>
public sealed class HornetWitchChargeSlash : HornetCrestChargeSlashCard
{
    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            HoverTipFactory.FromPower<HornetTwistedRootsPower>());

    private const string AssetEntry = "silksong_mod_card_hornet_witch_charge_slash";
    private const string RepeatVarName = "Repeat";
    private const string SilkVar = "Silk";
    private const string RootsVarName = "HornetTwistedRootsPower";

    internal const string ChargeAnimName = "charge_witch_slash";
    internal const float ChargeBodyFps = 25f;
    internal const float LoopAnimFps = 25f;
    internal const float VfxFrameDuration = 0.065f;
    private const float LungeDuration = 0.09f;
    private const float SecondWaveDelayNormal = 0.22f;
    private const float HitDelayNormal = 0.06f;
    private const float PostHitWaitNormal = 0.18f;
    private const float FirstVfxScale = 1.65f;
    private const float SecondVfxScale = 1.70f;
    private const float SecondVfxRotationDeg = 180f;

    public HornetWitchChargeSlash()
        : base(AssetEntry, TargetType.AllEnemies)
    {
    }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(3m, ValueProp.Move),
        new RepeatVar(6),
        new PowerVar<HornetTwistedRootsPower>(3m),
        new DynamicVar(SilkVar, 1m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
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

        int hits = Math.Max(1, base.DynamicVars[RepeatVarName].IntValue);
        await PerformWitchChargeSlashAsync(choiceContext, cardPlay, combatState, base.DynamicVars.Damage.BaseValue, hits);

        if (base.Owner == null)
        {
            return;
        }

        await SilkResource.GainSilk(base.Owner, (int)base.DynamicVars[SilkVar].BaseValue, this);
    }

    private async Task PerformWitchChargeSlashAsync(
        PlayerChoiceContext choiceContext,
        CardPlay cardPlay,
        ICombatState combatState,
        decimal damage,
        int hitCount)
    {
        Creature? ownerCreature = base.Owner?.Creature;
        HornetCreatureVisuals? visuals = HornetCreatureVisuals.TryGetForCreature(ownerCreature);
        Vector2? playerCenter = HornetCombatVfx.GetCreatureCenter(ownerCreature);
        Vector2? targetCenter = ResolveEnemyCenter(combatState);

        try
        {
            // 0.09s 极快冲至敌阵中心前方。
            HornetCrestAttackCard.TryLungeToTarget(visuals, playerCenter, targetCenter, LungeDuration);
            await WaitForAsync(LungeDuration);

            // 到位瞬间本体挥砍（25 FPS）+ 专属音效 + 敌阵中心第 1 圈环形大旋风藤斩。
            PlayChargeBody(ownerCreature, ChargeAnimName, ChargeBodyFps, SilksongAssetPaths.ChargeWitchSfx);
            if (targetCenter.HasValue)
            {
                HornetCombatVfx.PlayCrestSlashOnTarget(
                    targetCenter.Value,
                    "charge_witch_vfx",
                    scale: FirstVfxScale,
                    frameDuration: VfxFrameDuration);
            }

            // 约 0.22s 接循环动作与敌阵中心反向第 2 圈爆发。
            await WaitForAsync(SecondWaveDelayNormal);
            PlayChargeBody(ownerCreature, "charge_witch_loop", LoopAnimFps, sfxPath: null);
            if (targetCenter.HasValue)
            {
                HornetCombatVfx.PlayCrestSlashOnTarget(
                    targetCenter.Value,
                    "charge_witch_vfx",
                    scale: SecondVfxScale,
                    frameDuration: VfxFrameDuration,
                    rotationDeg: SecondVfxRotationDeg);
            }

            // 反向旋风爆发瞬间结算全体 6 段伤害并施加扭曲根须。
            await WaitForAsync(HitDelayNormal);
            await DamageCmd.Attack(damage)
                .FromCard(this, cardPlay)
                .TargetingAllOpponents(combatState)
                .WithHitCount(hitCount)
                .WithNoAttackerAnim()
                .Execute(choiceContext);

            int rootsAmount = base.DynamicVars[RootsVarName].IntValue;
            if (rootsAmount > 0)
            {
                IReadOnlyList<Creature> enemies = combatState.HittableEnemies;
                if (enemies != null)
                {
                    foreach (Creature enemy in enemies)
                    {
                        if (enemy == null || enemy.IsDead || !enemy.CanReceivePowers)
                        {
                            continue;
                        }

                        await PowerCmd.Apply<HornetTwistedRootsPower>(
                            choiceContext,
                            enemy,
                            rootsAmount,
                            base.Owner!.Creature,
                            this);
                    }
                }
            }

            await WaitForAsync(PostHitWaitNormal);
        }
        finally
        {
            await HornetCrestAttackCard.RestoreVisualsAfterAttackAsync(visuals);
        }
    }

    private static Vector2? ResolveEnemyCenter(ICombatState combatState)
    {
        Vector2? sideCenter = HornetCombatVfx.GetEnemySideCenter(combatState);
        if (sideCenter.HasValue)
        {
            return sideCenter;
        }

        IReadOnlyList<Creature> enemies = combatState.HittableEnemies;
        if (enemies == null)
        {
            return null;
        }

        foreach (Creature enemy in enemies)
        {
            if (enemy == null || enemy.IsDead)
            {
                continue;
            }

            Vector2? center = HornetCombatVfx.GetCreatureCenter(enemy);
            if (center.HasValue)
            {
                return center;
            }
        }

        return null;
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Damage.UpgradeValueBy(1m);
        base.DynamicVars[RootsVarName].UpgradeValueBy(1m);
    }
}
