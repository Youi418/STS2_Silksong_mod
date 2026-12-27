using System.Collections.Generic;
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
/// 通用基底攻击牌「珊瑚冲击」（Coral Impact）：稀有，2 费，攻击，全体。
/// 从壳王卡汗处偷学的招式：对全体敌人造成 8(11) 点伤害 2 次，获得固定 10(14) 点格挡，
/// 并施加 1 层原版【残影】（BlurPower）使本回合结束时格挡不会消失。
/// </summary>
public sealed class HornetCoralImpact : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_coral_impact";
    private const int BaseHits = 2;
    private const decimal BaseDamage = 8m;
    private const decimal BaseBlock = 10m;

    public HornetCoralImpact()
        : base(2, CardType.Attack, CardRarity.Rare, TargetType.AllEnemies, true)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            HoverTipFactory.Static(StaticHoverTip.Block));

    public override bool GainsBlock => true;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(BaseDamage, ValueProp.Move),
        new BlockVar(BaseBlock, ValueProp.Move)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var owner = base.Owner;
        ICombatState? combatState = base.CombatState;
        if (owner?.Creature == null || combatState == null)
        {
            return;
        }

        int hitEnemyCount = 0;
        float rightmostEnemyX = float.NegativeInfinity;
        IReadOnlyList<Creature>? enemies = combatState.HittableEnemies;
        if (enemies != null)
        {
            for (int i = 0; i < enemies.Count; i++)
            {
                Creature? enemy = enemies[i];
                if (enemy == null || enemy.IsDead || enemy.Side == owner.Creature.Side)
                {
                    continue;
                }

                hitEnemyCount++;
                Vector2? enemyCenter = HornetCombatVfx.GetCreatureCenter(enemy);
                if (enemyCenter.HasValue && enemyCenter.Value.X > rightmostEnemyX)
                {
                    rightmostEnemyX = enemyCenter.Value.X;
                }
            }
        }

        Vector2? ownerCenter = HornetCombatVfx.GetCreatureCenter(owner.Creature);
        Vector2 startPos = ownerCenter ?? new Vector2(0f, 400f);
        Vector2 endPos = hitEnemyCount > 0 && float.IsFinite(rightmostEnemyX)
            ? new Vector2(rightmostEnemyX + 140f, startPos.Y)
            : startPos + new Vector2(420f, 0f);

        if (hitEnemyCount > 0 && ownerCenter.HasValue)
        {
            HornetCreatureVisuals.TryPlayForCreature(
                owner.Creature,
                "hunter_attack",
                vfxName: null,
                sfxPath: null,
                fps: 24f);

            HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.CoralSpearAnticSfx);
            HornetCombatVfx.PlayCoralSpearAntic(startPos, endPos, 0.20f);
            HornetCombatVfx.PlayKhannAvatar(ownerCenter.Value + new Vector2(24f, -32f));
        }

        await Cmd.CustomScaledWait(0.16f, 0.20f);

        if (hitEnemyCount > 0 && ownerCenter.HasValue)
        {
            HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.CoralSpearEnter1Sfx);
            HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.CoralSpearEnter2Sfx);
            HornetCombatVfx.PlayCoralSpearRush(startPos, endPos);
            NGame.Instance?.ScreenShake(ShakeStrength.Medium, ShakeDuration.Short);
        }

        await Cmd.CustomScaledWait(0.26f, 0.30f);

        await DamageCmd.Attack(base.DynamicVars.Damage.BaseValue)
            .FromCard(this, cardPlay)
            .WithNoAttackerAnim()
            .WithHitCount(BaseHits)
            .TargetingAllOpponents(combatState)
            .Execute(choiceContext);

        await CreatureCmd.GainBlock(
            owner.Creature,
            base.DynamicVars.Block.BaseValue,
            ValueProp.Move,
            cardPlay);

        await PowerCmd.Apply<BlurPower>(
            choiceContext,
            owner.Creature,
            1m,
            owner.Creature,
            this);

        if (hitEnemyCount > 0 && ownerCenter.HasValue)
        {
            await Cmd.CustomScaledWait(0.14f, 0.18f);
            HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.CoralSpearDestroySfx);
            HornetCombatVfx.PlayCoralSpearBreak(startPos, endPos);
        }
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Damage.UpgradeValueBy(3m);
        base.DynamicVars.Block.UpgradeValueBy(4m);
    }
}
