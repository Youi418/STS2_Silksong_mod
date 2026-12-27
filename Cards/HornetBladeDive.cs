using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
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
/// 通用基底攻击牌「刃舞俯冲」（Blade Dive）：稀有，3 费，攻击，单体，带【织针】。
/// 本回合每打出过 1 张牌，此牌费用 -1（最低 0，回合结束自动重置）；
/// 对单个敌人造成 7(9) 点伤害 3 + 额外段数次；若以 0 费实际打出（含免费快刀减至 0 费），额外追加 1 次打击。
/// 原版表现：卡梅莉塔跃起旋刃（Tween 跃至目标左上方 + 锯轮旋转光环）→ 斜向俯冲拖尾 → 重砸落地
/// （impact_burst + HQ_ground_spear + 4 段原版音效）后结算伤害并归位。
/// </summary>
public sealed class HornetBladeDive : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_blade_dive";
    private const int BaseHits = 3;
    private const decimal BaseDamage = 7m;

    public HornetBladeDive()
        : base(3, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy, true)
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
        new DamageVar(BaseDamage, ValueProp.Move),
        new WandererBonusHitVar(BaseHits)
    ];

    /// <summary>本回合已打出牌数（不含本张正在结算费用的刃舞俯冲自身）线性降低本牌费用，最低 0 费。</summary>
    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        modifiedCost = originalCost;
        if (!base.IsMutable
            || card == null
            || !ReferenceEquals(card, this)
            || originalCost <= 0m)
        {
            return false;
        }

        Player? owner = base.Owner;
        ICombatState? combatState = base.CombatState;
        if (owner == null || combatState == null)
        {
            return false;
        }

        int playedThisTurn = CountPlayedCardsThisTurn(owner, combatState);
        if (playedThisTurn <= 0)
        {
            return false;
        }

        decimal newCost = Math.Max(0m, originalCost - playedThisTurn);
        if (newCost >= originalCost)
        {
            return false;
        }

        modifiedCost = newCost;
        return true;
    }

    private int CountPlayedCardsThisTurn(Player owner, ICombatState combatState)
    {
        int count = 0;
        foreach (CardPlayStartedEntry entry in CombatManager.Instance.History.CardPlaysStarted)
        {
            if (!entry.HappenedThisTurn(combatState))
            {
                continue;
            }

            CardPlay? play = entry.CardPlay;
            if (play == null
                || play.Player != owner
                || ReferenceEquals(play.Card, this))
            {
                continue;
            }

            count++;
        }

        return count;
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var owner = base.Owner;
        ICombatState? combatState = base.CombatState;
        Creature? target = cardPlay.Target;
        if (owner?.Creature == null || combatState == null || target == null)
        {
            return;
        }

        int hits = BaseHits + HornetWandererCrest.GetBonusHitCount(owner);
        bool paidZeroEnergy = cardPlay.Resources.EnergySpent <= 0;
        if (paidZeroEnergy)
        {
            hits++;
        }

        HornetCreatureVisuals? visuals = HornetCreatureVisuals.TryGetForCreature(owner.Creature);
        Vector2? targetCenter = HornetCombatVfx.GetCreatureCenter(target);
        AnimatedSprite2D? wheel = null;

        try
        {
            if (targetCenter.HasValue)
            {
                // Phase 1：跃至目标左上方并蓄势化作实色猩红锯轮（约 0.24s）
                Vector2 jumpPos = targetCenter.Value + new Vector2(-190f, -210f);
                HornetCreatureVisuals.TryPlayForCreature(
                    owner.Creature,
                    "hunter_attack",
                    vfxName: null,
                    sfxPath: null,
                    fps: 24f);

                visuals?.TweenVisualToGlobalPosition(jumpPos, 0.11f);
                HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.CarmelitaJumpSfx);
                await Cmd.CustomScaledWait(0.11f, 0.13f);

                visuals?.SetVisualBodyVisible(false);
                wheel = HornetCombatVfx.SpawnBladeDiveWheel(jumpPos);
                HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.CarmelitaSpinSfx);
                if (wheel != null && GodotObject.IsInstanceValid(wheel))
                {
                    wheel.Scale = Vector2.One * 0.85f;
                    Tween chargeTween = wheel.CreateTween();
                    chargeTween.TweenProperty(wheel, "scale", Vector2.One * 1.08f, 0.15f)
                        .SetTrans(Tween.TransitionType.Quad)
                        .SetEase(Tween.EaseType.Out);
                }

                await Cmd.CustomScaledWait(0.15f, 0.18f);

                // Phase 2：锯轮本体拖尾 + 残影斜向高速冲撞目标（0.14s）
                HornetCombatVfx.PlayBladeDiveTrail(jumpPos, targetCenter.Value);
                if (wheel != null && GodotObject.IsInstanceValid(wheel))
                {
                    wheel.MoveToFront();
                    Tween diveTween = wheel.CreateTween();
                    diveTween.TweenProperty(wheel, "global_position", targetCenter.Value, 0.14f)
                        .SetTrans(Tween.TransitionType.Quad)
                        .SetEase(Tween.EaseType.In);
                }

                visuals?.TweenVisualToGlobalPosition(targetCenter.Value, 0.14f);
                await Cmd.CustomScaledWait(0.14f, 0.17f);

                // Phase 3：砸地爆裂 + 骨刺破土 + 锯轮留场高速切割同步多段命中
                HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.CarmelitaSpinLandSfx);
                HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.CarmelitaSpikesSfx);
                HornetCombatVfx.PlayBladeDiveImpact(targetCenter.Value);
                NGame.Instance?.ScreenShake(ShakeStrength.Strong, ShakeDuration.Short);
                if (wheel != null && GodotObject.IsInstanceValid(wheel))
                {
                    wheel.GlobalPosition = targetCenter.Value;
                }

                await Cmd.CustomScaledWait(0.05f, 0.07f);

                Task damageTask = DamageCmd.Attack(base.DynamicVars.Damage.BaseValue)
                    .FromCard(this, cardPlay)
                    .WithNoAttackerAnim()
                    .Targeting(target)
                    .WithHitCount(hits)
                    .Execute(choiceContext);
                await Cmd.CustomScaledWait(0.18f, 0.20f);
                await damageTask;
            }
            else
            {
                await Cmd.CustomScaledWait(0.08f, 0.10f);
                await DamageCmd.Attack(base.DynamicVars.Damage.BaseValue)
                    .FromCard(this, cardPlay)
                    .WithNoAttackerAnim()
                    .Targeting(target)
                    .WithHitCount(hits)
                    .Execute(choiceContext);
            }
        }
        finally
        {
            if (wheel != null && GodotObject.IsInstanceValid(wheel))
            {
                if (!wheel.IsQueuedForDeletion())
                {
                    wheel.QueueFree();
                }
            }

            visuals?.SetVisualBodyVisible(true);
            await HornetCrestAttackCard.RestoreVisualsAfterAttackAsync(visuals);
        }
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Damage.UpgradeValueBy(2m);
    }
}
