using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using SilksongMod.Relics;
using SilksongMod.Vfx;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 通用基底攻击牌「花粉尖啸」（Pollen Shriek）：稀有，X 费，攻击，全体。
/// 从花王尼莱斯处偷学的招式：对全体敌人造成 7(10) 点伤害 X 次（不接入任何【织针】联动），
/// 施加 3(4)X 层原版中毒（严格按实际消耗能量 X 计），随后触发一次全体存活敌人身上的【中毒】伤害
/// （等量无视格挡伤害且不衰减中毒层数）；X = 0 时完全不生效。
/// </summary>
public sealed class HornetPollenShriek : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_pollen_shriek";
    private const string PoisonVarName = "Poison";
    private const decimal BaseDamage = 7m;
    private const decimal BasePoisonPerEnergy = 3m;
    private const float TauntFps = 24f;
    private const float AnticHoldSeconds = 0.42f;

    /// <summary>原版 PowerModel.Flash() 为 protected，缓存反射方法用于触发中毒图标闪烁反馈。</summary>
    private static readonly MethodInfo? PowerFlashMethod =
        typeof(PowerModel).GetMethod("Flash", BindingFlags.Instance | BindingFlags.NonPublic);

    public HornetPollenShriek()
        : base(0, CardType.Attack, CardRarity.Rare, TargetType.AllEnemies, true)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            HoverTipFactory.FromPower<PoisonPower>());

    protected override bool HasEnergyCostX => true;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(BaseDamage, ValueProp.Move),
        new IntVar(PoisonVarName, BasePoisonPerEnergy)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var owner = base.Owner;
        ICombatState? combatState = base.CombatState;
        if (owner?.Creature == null || combatState == null)
        {
            return;
        }

        int x = ResolveEnergyXValue();
        if (x <= 0)
        {
            return;
        }

        int hits = x;
        int poisonPerEnergy = base.DynamicVars[PoisonVarName].IntValue;
        int poisonAmount = poisonPerEnergy * x;

        Vector2? casterCenter = HornetCombatVfx.GetCreatureCenter(owner.Creature);
        Vector2? center = HornetCombatVfx.GetEnemySideCenter(combatState) ?? casterCenter;
        List<Vector2> enemyPositions = [];
        IReadOnlyList<Creature>? hittableEnemies = combatState.HittableEnemies;
        if (hittableEnemies != null)
        {
            for (int i = 0; i < hittableEnemies.Count; i++)
            {
                Creature? enemy = hittableEnemies[i];
                if (enemy == null || enemy.IsDead || enemy.Side == owner.Creature.Side)
                {
                    continue;
                }

                Vector2? enemyCenter = HornetCombatVfx.GetCreatureCenter(enemy);
                if (enemyCenter.HasValue)
                {
                    enemyPositions.Add(enemyCenter.Value);
                }
            }
        }

        HornetCreatureVisuals.TryPlayForCreature(
            owner.Creature,
            "challenge_taunt",
            vfxName: null,
            sfxPath: SilksongAssetPaths.PollenShriekScreamSfx,
            fps: TauntFps);

        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.PollenShriekAnticSfx);
        if (center.HasValue)
        {
            Vector2 casterPos = casterCenter ?? center.Value;
            HornetCombatVfx.PlayPollenShriekAntic(casterPos, center.Value, AnticHoldSeconds);
            HornetCombatVfx.PlayNylethAvatar(casterPos + new Vector2(36f, -40f));
        }

        await Cmd.CustomScaledWait(0.40f, 0.44f);

        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.PollenShriekExplodeSfx);
        if (center.HasValue)
        {
            HornetCombatVfx.PlayPollenShriekBurst(center.Value, enemyPositions, hits);
        }

        await DamageCmd.Attack(base.DynamicVars.Damage.BaseValue)
            .FromCard(this, cardPlay)
            .WithNoAttackerAnim()
            .WithHitCount(hits)
            .TargetingAllOpponents(combatState)
            .Execute(choiceContext);

        if (poisonAmount <= 0 || owner.Creature.IsDead)
        {
            return;
        }

        IReadOnlyList<Creature>? enemies = combatState.HittableEnemies;
        if (enemies == null)
        {
            return;
        }

        for (int i = 0; i < enemies.Count; i++)
        {
            Creature? enemy = enemies[i];
            if (enemy == null
                || enemy.IsDead
                || enemy.Side == owner.Creature.Side
                || !enemy.CanReceivePowers)
            {
                continue;
            }

            await PowerCmd.Apply<PoisonPower>(
                choiceContext,
                enemy,
                poisonAmount,
                owner.Creature,
                this);
        }

        // 触发一次全体存活敌人身上的【中毒】伤害：等量无视格挡伤害且不衰减中毒层数。
        IReadOnlyList<Creature>? poisonTargets = combatState.HittableEnemies;
        if (poisonTargets == null)
        {
            return;
        }

        for (int i = 0; i < poisonTargets.Count; i++)
        {
            Creature? enemy = poisonTargets[i];
            if (enemy == null
                || enemy.IsDead
                || enemy.Side == owner.Creature.Side)
            {
                continue;
            }

            PoisonPower? poison = enemy.GetPower<PoisonPower>();
            if (poison == null || poison.Amount <= 0)
            {
                continue;
            }

            int poisonDamage = poison.Amount;
            try
            {
                PowerFlashMethod?.Invoke(poison, null);
            }
            catch (System.Exception)
            {
                // 视觉闪烁失败不影响伤害结算。
            }

            await CreatureCmd.Damage(
                choiceContext,
                enemy,
                poisonDamage,
                ValueProp.Unblockable | ValueProp.Unpowered,
                owner.Creature,
                this,
                cardPlay);
        }
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Damage.UpgradeValueBy(3m);
        base.DynamicVars[PoisonVarName].UpgradeValueBy(1m);
    }
}
