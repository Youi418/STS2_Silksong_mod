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
/// 白卡「灵丝风暴」（Thread Storm）：1 费 / 4 灵丝，攻击，对全体敌人造成 4(5) 点伤害 3(4) 次。
/// 多段攻击仅播放一次角色动作（OnlyPlayAnimOnce）。
/// </summary>
public sealed class HornetSilkStorm : HornetSilkSkillCard
{
    public const string AnimName = "silk_storm";
    public const string VfxName = "silk_storm_vfx";
    private const string HitsVarName = "Hits";

    public HornetSilkStorm()
        : base(1, CardType.Attack, CardRarity.Uncommon, TargetType.AllEnemies, "silksong_mod_card_hornet_silk_storm")
    {
    }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(4m, ValueProp.Move),
        new RepeatVar(HitsVarName, 3)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ICombatState? combatState = base.CombatState;
        if (base.Owner == null || combatState == null)
        {
            return;
        }

        int hits = base.DynamicVars[HitsVarName].IntValue;
        HornetCreatureVisuals.TryPlayForCreature(
            base.Owner.Creature,
            AnimName,
            VfxName,
            SilksongAssetPaths.SilkStormSfx);

        var attack = DamageCmd.Attack(base.DynamicVars.Damage.BaseValue)
            .FromCard(this, cardPlay)
            .TargetingAllOpponents(combatState)
            .WithHitCount(hits)
            .OnlyPlayAnimOnce();

        if (!HornetCreatureVisuals.HasVfxFrames(VfxName))
        {
            attack = attack.WithHitFx("vfx/vfx_attack_slash");
        }

        await attack.Execute(choiceContext);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Damage.UpgradeValueBy(1m);
        base.DynamicVars[HitsVarName].UpgradeValueBy(1m);
    }
}
