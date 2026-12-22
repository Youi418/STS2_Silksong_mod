using System.Collections.Generic;
using System.Threading.Tasks;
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
using SilksongMod.Characters;
using SilksongMod.Mechanics;

namespace SilksongMod.Cards;

/// <summary>
/// 白卡「丝刃冲刺」（Sharp Dart）：1 费 / 4 灵丝，攻击，
/// 对全体敌人造成 12(16) 点伤害并抽 1(2) 张牌；
/// 每击碎 1 名敌人的格挡或击杀敌人（同一敌人同时破盾+击杀计 1 名），返还 1 点能量与 3 点灵丝。
/// </summary>
public sealed class HornetSilkBladeDash : HornetSilkSkillCard
{
    public const string AnimName = "silk_blade_dash";
    public const string VfxName = "silk_blade_dash_vfx";
    private const int SilkRefundPerTrigger = 3;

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
        if (base.Owner == null || combatState == null)
        {
            return;
        }

        HornetCreatureVisuals.TryPlayForCreature(
            base.Owner.Creature,
            AnimName,
            VfxName,
            SilksongAssetPaths.SilkBladeDashSfx);

        var attack = DamageCmd.Attack(base.DynamicVars.Damage.BaseValue)
            .FromCard(this, cardPlay)
            .TargetingAllOpponents(combatState);

        if (!HornetCreatureVisuals.HasVfxFrames(VfxName))
        {
            attack = attack.WithHitFx("vfx/vfx_attack_slash");
        }

        AttackCommand command = await attack.Execute(choiceContext);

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
            await PlayerCmd.GainEnergy(triggerCount, base.Owner);
            await SilkResource.GainSilk(base.Owner, triggerCount * SilkRefundPerTrigger, this);
        }

        await CardPileCmd.Draw(choiceContext, base.DynamicVars.Cards.BaseValue, base.Owner);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Damage.UpgradeValueBy(4m);
        base.DynamicVars.Cards.UpgradeValueBy(1m);
    }
}
