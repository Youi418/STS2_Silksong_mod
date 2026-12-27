using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using STS2RitsuLib.Combat.SecondaryResources;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 通用基底攻击牌「挑战」（Challenge）：罕见，0 费 + 1 灵丝，攻击，单体，<b>无【织针】标签</b>。
/// 造成 5(10) 点伤害；目标意图为攻击时获得 1 点能量，否则施加 1 层【易伤】。
/// 消耗 1 丝且不自产丝；原版表现：Taunt 前 10 帧 @24 FPS + Garama 挑衅语音。
/// </summary>
public sealed class HornetChallenge : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_challenge";
    private const int SilkCost = 1;
    private const float TauntFps = 24f;

    public HornetChallenge()
        : base(0, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy, true)
    {
        this.SecondaryCosts().Set(SilkResource.Id, SilkCost);
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HoverTipFactory.FromPower<VulnerablePower>());

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(5m, ValueProp.Move)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var owner = base.Owner;
        Creature? target = cardPlay.Target;
        if (owner?.Creature == null || target == null)
        {
            return;
        }

        bool targetAttacks = target.Monster?.IntendsToAttack ?? false;

        HornetCreatureVisuals.TryPlayForCreature(
            owner.Creature,
            "challenge_taunt",
            vfxName: null,
            sfxPath: SilksongAssetPaths.ChallengeGaramaSfx,
            fps: TauntFps);

        await Cmd.CustomScaledWait(0.12f, 0.16f);

        await DamageCmd.Attack(base.DynamicVars.Damage.BaseValue)
            .FromCard(this, cardPlay)
            .WithNoAttackerAnim()
            .Targeting(target)
            .WithHitCount(1)
            .Execute(choiceContext);

        if (targetAttacks)
        {
            if (!owner.Creature.IsDead)
            {
                await PlayerCmd.GainEnergy(1m, owner);
            }
        }
        else if (!target.IsDead && target.CanReceivePowers)
        {
            await PowerCmd.Apply<VulnerablePower>(
                choiceContext,
                target,
                1m,
                owner.Creature,
                this);
        }
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Damage.UpgradeValueBy(5m);
    }
}
