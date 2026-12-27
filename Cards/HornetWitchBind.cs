using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Mechanics;
using SilksongMod.Powers;

using MegaCrit.Sts2.Core.HoverTips;
namespace SilksongMod.Cards;

/// <summary>
/// 女巫纹章专属 `[女巫]缚丝`：0 费 / 6 丝，技能，锁定不可删/变/入白槽；
/// <b>完全替换基础格挡与基础回血</b>（不产生标准 8(12) 格挡 / 5(7) 回血，也不计入 1/2/4 缚丝回血配额）：
/// - 播放 hunter_bind 动作 / 特效 / 音效；
/// - 扭曲虹吸：遍历 <c>CombatState.HittableEnemies</c> 中所有持有 <see cref="HornetTwistedRootsPower"/> 的存活敌人，
///   对每名敌人造成「其扭曲根须层数 × <c>Multiplier</c>（3/4）」点伤害（不清除扭曲根须）；
/// - 累计实际造成的总伤害（<see cref="DamageResult.TotalDamage"/> 之和）：
///   若 &gt; 0，则获得等量格挡（<see cref="ValueProp.Unpowered"/>），并按总伤 20% 回复生命（不计入回血配额，
///   总伤 ≥ 5 时至少回复 1 点）。
/// </summary>
public sealed class HornetWitchBind : HornetCrestBindCard, IHornetLockedDeckCard
{
    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            HoverTipFactory.FromPower<HornetTwistedRootsPower>(),
            HoverTipFactory.Static(StaticHoverTip.Block));

    private const string MultiplierVar = "Multiplier";
    private const decimal HealFraction = 0.2m;
    private const int MinimumHealThresholdTotalDamage = 5;

    public HornetWitchBind()
        : base("silksong_mod_card_hornet_witch_bind")
    {
    }

    protected override bool UsesStandardBindCore => false;

    protected override bool UsesStandardBindHealQuota => false;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DynamicVar(MultiplierVar, 3m)
    ];

    protected override async Task OnAfterStandardBindAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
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

        int multiplier = Math.Max(1, base.DynamicVars[MultiplierVar].IntValue);

        // 先快照持有扭曲根须的存活敌人，避免多段伤害结算中列表变化导致遍历异常。
        List<Creature> rootedEnemies = [];
        IReadOnlyList<Creature> enemies = combatState.HittableEnemies;
        if (enemies != null)
        {
            foreach (Creature enemy in enemies)
            {
                if (enemy == null || enemy.IsDead)
                {
                    continue;
                }

                HornetTwistedRootsPower? roots = enemy.GetPower<HornetTwistedRootsPower>();
                if (roots != null && roots.Amount > 0)
                {
                    rootedEnemies.Add(enemy);
                }
            }
        }

        int totalDamage = 0;
        foreach (Creature enemy in rootedEnemies)
        {
            if (enemy.IsDead)
            {
                continue;
            }

            HornetTwistedRootsPower? roots = enemy.GetPower<HornetTwistedRootsPower>();
            if (roots == null || roots.Amount <= 0)
            {
                continue;
            }

            decimal damage = roots.Amount * (decimal)multiplier;
            AttackCommand command = await DamageCmd.Attack(damage)
                .FromCard(this, cardPlay)
                .WithNoAttackerAnim()
                .Targeting(enemy)
                .Execute(choiceContext);

            if (command?.Results == null)
            {
                continue;
            }

            foreach (List<DamageResult> group in command.Results)
            {
                if (group == null)
                {
                    continue;
                }

                foreach (DamageResult result in group)
                {
                    if (result != null)
                    {
                        totalDamage += result.TotalDamage;
                    }
                }
            }
        }

        if (totalDamage <= 0)
        {
            return;
        }

        await CreatureCmd.GainBlock(base.Owner.Creature, totalDamage, ValueProp.Unpowered, cardPlay);

        decimal heal = Math.Round(totalDamage * HealFraction, MidpointRounding.AwayFromZero);
        if (totalDamage >= MinimumHealThresholdTotalDamage && heal < 1m)
        {
            heal = 1m;
        }

        if (heal > 0m)
        {
            // 吸血不计入 HornetBindRules 的 1/2/4 回血配额。
            await CreatureCmd.Heal(base.Owner.Creature, heal);
        }
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars[MultiplierVar].UpgradeValueBy(1m);
    }
}
