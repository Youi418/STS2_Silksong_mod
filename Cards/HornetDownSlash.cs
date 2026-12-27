using System;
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
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using SilksongMod.Relics;
using SilksongMod.Vfx;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 通用基底攻击牌「下劈」（Down Slash）：普通，1 费，攻击，单体，带【织针】。
/// 造成 4(6) 点伤害 2 次（接入漫游者【疾风连斩】额外段数）；若目标意图为攻击，抽 1 张牌（仅抽 1 次）。
/// 原版表现：DownSlashEffect 5 帧 @33 FPS（复用 hunter_attack 本体动作与 crest_hunter_slash.ogg）。
/// </summary>
public sealed class HornetDownSlash : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_down_slash";
    private const int BaseHits = 2;
    private const int DrawOnAttackIntent = 1;
    private const float BodyFps = 24f;
    private const float VfxFps = 33f;
    private const int VfxFrameCount = 5;

    public HornetDownSlash()
        : base(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy, true)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
    [
        SilkKeywords.NeedleKeyword
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(4m, ValueProp.Move),
        new WandererBonusHitVar(BaseHits)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var owner = base.Owner;
        Creature? target = cardPlay.Target;
        if (owner?.Creature == null || target == null)
        {
            return;
        }

        int hits = Math.Max(1, BaseHits + HornetWandererCrest.GetBonusHitCount(owner));
        bool targetAttacks = target.Monster?.IntendsToAttack ?? false;
        Vector2? targetCenter = HornetCombatVfx.GetCreatureCenter(target);

        HornetCreatureVisuals.TryPlayForCreature(
            owner.Creature,
            "hunter_attack",
            vfxName: null,
            sfxPath: SilksongAssetPaths.CrestHunterSlashSfx,
            fps: BodyFps);

        if (targetCenter.HasValue)
        {
            HornetCombatVfx.PlayAtPosition(
                targetCenter.Value,
                DownSlashEffectFrame,
                fps: VfxFps,
                scale: 1.0f,
                loops: 1);
        }

        await Cmd.CustomScaledWait(0.10f, 0.13f);

        await DamageCmd.Attack(base.DynamicVars.Damage.BaseValue)
            .FromCard(this, cardPlay)
            .WithNoAttackerAnim()
            .Targeting(target)
            .WithHitCount(hits)
            .Execute(choiceContext);

        if (targetAttacks
            && !owner.Creature.IsDead
            && !CombatManager.Instance.IsOverOrEnding)
        {
            await CardPileCmd.Draw(choiceContext, DrawOnAttackIntent, owner);
        }
    }

    private static string DownSlashEffectFrame(int index) =>
        index < VfxFrameCount
            ? SilksongAssetPaths.HornetCombatVfxFrame("down_slash_effect", index)
            : string.Empty;

    protected override void OnUpgrade()
    {
        base.DynamicVars.Damage.UpgradeValueBy(2m);
    }
}
