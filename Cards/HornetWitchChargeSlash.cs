using System;
using System.Collections.Generic;
using System.Threading.Tasks;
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

namespace SilksongMod.Cards;

/// <summary>
/// 女巫纹章「蓄力斩」形态（罕见；非池代表形态，不进常规奖励/商店/随机生成/变形池，仅由切纹章替换或展示对齐生成，池权重严格 1×）：
/// 3 费，攻击，<b>全体目标（<see cref="TargetType.AllEnemies"/>）</b>，保留降费 1 次，无【织针】；
/// 对全体敌人造成 3(4) 点伤害 6 次（播放 hunter_attack 动作与音效），随后对全体存活敌人施加 3(4) 层
/// 【扭曲根须】，并独立产丝 +1。
/// </summary>
public sealed class HornetWitchChargeSlash : HornetCrestChargeSlashCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_witch_charge_slash";
    private const string RepeatVarName = "Repeat";
    private const string SilkVar = "Silk";
    private const string RootsVarName = "HornetTwistedRootsPower";
    private const float AttackAnimFps = 24f;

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

        // 自定义动作攻击：播放 hunter_attack 本体动作 + 刀光特效 + 音效，并禁用引擎默认攻击动画。
        HornetCreatureVisuals.TryPlayForCreature(
            base.Owner.Creature,
            HornetCrestAttackCard.AttackAnimName,
            HornetCrestAttackCard.AttackVfxName,
            SilksongAssetPaths.HunterAttackSfx,
            fps: AttackAnimFps);

        await Cmd.CustomScaledWait(0.08f, 0.12f);

        await DamageCmd.Attack(base.DynamicVars.Damage.BaseValue)
            .FromCard(this, cardPlay)
            .TargetingAllOpponents(combatState)
            .WithHitCount(hits)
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
                        base.Owner.Creature,
                        this);
                }
            }
        }

        await SilkResource.GainSilk(base.Owner, (int)base.DynamicVars[SilkVar].BaseValue, this);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Damage.UpgradeValueBy(1m);
        base.DynamicVars[RootsVarName].UpgradeValueBy(1m);
    }
}
