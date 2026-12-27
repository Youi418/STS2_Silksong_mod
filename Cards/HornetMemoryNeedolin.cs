using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using STS2RitsuLib.Combat.SecondaryResources;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 通用基底牌「织忆弦针」：罕见，1 费 + 2 灵丝，技能（全体队友目标 Type = AllAllies），获得格挡；
/// - 全体队友（单人时为自身）获得 8(11) 点格挡：沿用原版 <c>Rally</c> 的
///   <c>CombatState.GetTeammatesOf(owner.Creature)</c> 遍历存活玩家单位；
/// - 召唤 2 只小钟道兽（不占随从槽）各撞击随机存活敌人 1 次，每只固定 7 点伤害，目标选择使用
///   游戏确定性 RNG <c>Owner.RunState.Rng.CombatTargets</c>。
/// </summary>
public sealed class HornetMemoryNeedolin : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_memory_needolin";
    private const string BindAnimName = "hunter_bind";
    private const string RepeatVarName = "Repeat";

    public HornetMemoryNeedolin()
        : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.AllAllies, true)
    {
        this.SecondaryCosts().Set(SilkResource.Id, 2);
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    public override bool GainsBlock => true;

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HoverTipFactory.Static(StaticHoverTip.Block));

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(8m, ValueProp.Move),
        new DamageVar(7m, ValueProp.Move),
        new RepeatVar(2)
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

        HornetCreatureVisuals.TryPlayForCreature(
            base.Owner.Creature,
            BindAnimName,
            null,
            SilksongAssetPaths.HunterBindSfx,
            sfxGainOffsetDb: -3f);

        // 全体队友（单人时即自身）获得格挡：与原版 Rally 一致遍历 GetTeammatesOf。
        IReadOnlyList<Creature> teammates = combatState.GetTeammatesOf(base.Owner.Creature);
        foreach (Creature teammate in teammates)
        {
            if (teammate == null || !teammate.IsAlive || !teammate.IsPlayer)
            {
                continue;
            }

            await CreatureCmd.GainBlock(teammate, base.DynamicVars.Block, cardPlay);
        }

        // 召唤 Repeat 只小钟道兽，各自撞击 1 名随机存活敌人（确定性 RNG：CombatTargets）。
        int bellCount = base.DynamicVars[RepeatVarName].IntValue;
        for (int i = 0; i < bellCount; i++)
        {
            IReadOnlyList<Creature> enemies = combatState.HittableEnemies;
            if (enemies == null || enemies.Count == 0)
            {
                break;
            }

            Creature? target = base.Owner.RunState.Rng.CombatTargets.NextItem(enemies);
            if (target == null || target.IsDead)
            {
                continue;
            }

            await DamageCmd.Attack(base.DynamicVars.Damage.BaseValue)
                .FromCard(this, cardPlay)
                .Targeting(target)
                .WithHitFx("vfx/vfx_attack_blunt")
                .Execute(choiceContext);
        }
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Block.UpgradeValueBy(3m);
    }
}
