using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Characters;

namespace SilksongMod.Cards;

/// <summary>
/// 白卡「丝之矛」（Silk Spear）：0 费 / 4 灵丝，攻击，对全体敌人造成 10(14) 点伤害。
/// </summary>
public sealed class HornetSilkSpear : HornetSilkSkillCard
{
    public const string AnimName = "silk_spear";
    public const string VfxName = "silk_spear_vfx";

    public HornetSilkSpear()
        : base(0, CardType.Attack, CardRarity.Common, TargetType.AllEnemies, "silksong_mod_card_hornet_silk_spear")
    {
    }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(10m, ValueProp.Move)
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
            SilksongAssetPaths.SilkSpearSfx);

        var attack = DamageCmd.Attack(base.DynamicVars.Damage.BaseValue)
            .FromCard(this, cardPlay)
            .TargetingAllOpponents(combatState);

        if (!HornetCreatureVisuals.HasVfxFrames(VfxName))
        {
            attack = attack.WithHitFx("vfx/vfx_attack_slash");
        }

        await attack.Execute(choiceContext);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Damage.UpgradeValueBy(4m);
    }
}
