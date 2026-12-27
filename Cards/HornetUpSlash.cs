using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using SilksongMod.Relics;
using SilksongMod.Vfx;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 通用基底攻击牌「上劈」（Up Slash）：普通，1 费，攻击，单体，带【织针】。
/// 造成 6(9) 点伤害，获得 5(7) 点格挡；命中段数接入漫游者【疾风连斩】额外段数（格挡仅获得 1 次）。
/// 原版表现：UpSlash 7 帧 @24 FPS + UpSlashEffect 6 帧 @24 FPS + crest_hunter_slash.ogg。
/// </summary>
public sealed class HornetUpSlash : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_up_slash";
    private const string AnimName = "up_slash";
    private const float BodyFps = 24f;
    private const float VfxFps = 24f;
    private const int VfxFrameCount = 6;

    public HornetUpSlash()
        : base(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy, true)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
    [
        SilkKeywords.NeedleKeyword
    ];

    public override bool GainsBlock => true;

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HoverTipFactory.Static(StaticHoverTip.Block));

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(6m, ValueProp.Move),
        new BlockVar(5m, ValueProp.Move)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var owner = base.Owner;
        Creature? target = cardPlay.Target;
        if (owner?.Creature == null || target == null)
        {
            return;
        }

        int hits = 1 + HornetWandererCrest.GetBonusHitCount(owner);
        Vector2? targetCenter = HornetCombatVfx.GetCreatureCenter(target);

        HornetCreatureVisuals.TryPlayForCreature(
            owner.Creature,
            AnimName,
            vfxName: null,
            sfxPath: SilksongAssetPaths.CrestHunterSlashSfx,
            fps: BodyFps);

        if (targetCenter.HasValue)
        {
            HornetCombatVfx.PlayAtPosition(
                targetCenter.Value,
                UpSlashEffectFrame,
                fps: VfxFps,
                scale: 1.15f,
                loops: 1);
        }

        await Cmd.CustomScaledWait(0.10f, 0.13f);

        await DamageCmd.Attack(base.DynamicVars.Damage.BaseValue)
            .FromCard(this, cardPlay)
            .WithNoAttackerAnim()
            .Targeting(target)
            .WithHitCount(hits)
            .Execute(choiceContext);

        if (!owner.Creature.IsDead)
        {
            await CreatureCmd.GainBlock(
                owner.Creature,
                base.DynamicVars.Block.BaseValue,
                ValueProp.Move,
                cardPlay);
        }
    }

    private static string UpSlashEffectFrame(int index) =>
        index < VfxFrameCount
            ? SilksongAssetPaths.HornetCombatVfxFrame("up_slash_effect", index)
            : string.Empty;

    protected override void OnUpgrade()
    {
        base.DynamicVars.Damage.UpgradeValueBy(3m);
        base.DynamicVars.Block.UpgradeValueBy(2m);
    }
}
