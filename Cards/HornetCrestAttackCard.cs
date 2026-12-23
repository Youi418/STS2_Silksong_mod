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
using SilksongMod.Vfx;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 大黄蜂（Hornet）纹章专属 `[纹章]攻击` 抽象基类：
/// - 1 费、攻击、基础稀有度、带【织针】关键词（每打出 1 张获得 1 点灵丝，由织者纺锤统一结算）；
/// - 基础伤害 6(9)（标准可升级）；
/// - 出牌时播放 9 帧猎手突刺本体动作 "hunter_attack"（24 FPS）+ 刀光特效 "hunter_attack_vfx" + 音效 hunter_attack.ogg，
///   同步前冲位移并在 try...finally 中必归位；自定义刀光序列帧缺失时自动回退原版 vfx/vfx_attack_slash。
/// </summary>
public abstract class HornetCrestAttackCard : ModCardTemplate
{
    public const string AttackAnimName = "hunter_attack";
    public const string AttackVfxName = "hunter_attack_vfx";

    private const float AttackFps = 24f;
    private const float LungeDuration = 0.11f;
    private const float LungeOffsetFromTargetX = 150f;
    private const float MinLungeAdvance = 80f;
    private const float MaxLungeAdvance = 260f;
    private const float RestoreDuration = 0.14f;

    private readonly string _assetEntry;

    protected HornetCrestAttackCard(string assetEntry)
        : base(1, CardType.Attack, CardRarity.Basic, TargetType.AnyEnemy, true)
    {
        _assetEntry = assetEntry;
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(_assetEntry);

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
    [
        SilkKeywords.NeedleKeyword
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    /// <summary>基础单段伤害（各纹章可重写，默认 6）。</summary>
    protected virtual decimal BaseDamage => 6m;

    /// <summary>升级增加的伤害（默认 +3）。</summary>
    protected virtual decimal UpgradeDamage => 3m;

    /// <summary>攻击段数（默认 1；漫游者为 2）。</summary>
    protected virtual int HitCount => 1;

    protected override IEnumerable<DynamicVar> CanonicalVars
    {
        get
        {
            yield return new DamageVar(BaseDamage, ValueProp.Move);
            if (HitCount > 1)
            {
                yield return new RepeatVar(HitCount);
            }
        }
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await ExecuteHunterAttackAsync(this, choiceContext, cardPlay, base.DynamicVars.Damage.BaseValue, HitCount);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Damage.UpgradeValueBy(UpgradeDamage);
    }

    /// <summary>
    /// 基础攻击共用演出与结算（供 <see cref="HornetCrestAttackCard"/> 与本项目其余基础攻击牌复用）：
    /// 1. 播放 9 帧猎手突刺本体动作（24 FPS）+ 刀光特效 + 音效，并同步前冲到目标前方；
    /// 2. 等待前摇与突刺瞬间后以 <c>.WithNoAttackerAnim()</c> 结算伤害（避免引擎默认攻击动画打断自定义动作）；
    /// 3. <c>try...finally</c> 必归位：战斗仍在进行时平滑归位，战斗结束或实体失效时立即归位。
    /// </summary>
    internal static async Task ExecuteHunterAttackAsync(
        CardModel card,
        PlayerChoiceContext choiceContext,
        CardPlay cardPlay,
        decimal damage,
        int hitCount = 1,
        decimal extraBonusDamage = 0m,
        bool unblockable = false,
        bool forcedTrueDamage = false)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target, "cardPlay.Target");

        Creature? ownerCreature = card.Owner?.Creature;
        HornetCreatureVisuals? visuals = HornetCreatureVisuals.TryGetForCreature(ownerCreature);
        Vector2? playerCenter = HornetCombatVfx.GetCreatureCenter(ownerCreature);
        Vector2? targetCenter = HornetCombatVfx.GetCreatureCenter(cardPlay.Target);

        try
        {
            HornetCreatureVisuals.TryPlayForCreature(
                ownerCreature,
                AttackAnimName,
                AttackVfxName,
                SilksongAssetPaths.HunterAttackSfx,
                fps: AttackFps);

            if (visuals != null
                && GodotObject.IsInstanceValid(visuals)
                && playerCenter.HasValue
                && targetCenter.HasValue)
            {
                Vector2 playerPos = playerCenter.Value;
                Vector2 targetPos = targetCenter.Value;
                float lungeX = Mathf.Clamp(
                    targetPos.X - LungeOffsetFromTargetX,
                    playerPos.X + MinLungeAdvance,
                    playerPos.X + MaxLungeAdvance);
                visuals.TweenVisualToGlobalPosition(new Vector2(lungeX, playerPos.Y), LungeDuration);
            }

            // 前摇与挥针瞬间：第 4～5 帧突刺瞬间结算伤害，本体挥针与伤害/斩击同步。
            await Cmd.CustomScaledWait(0.08f, 0.12f);

            decimal totalDamage = damage + extraBonusDamage;
            if (forcedTrueDamage)
            {
                // 强制真实伤害：直接经 HornetTrueDamageRules 扣血（无视格挡/减伤/无形/锁血）。
                await HornetTrueDamageRules.DealForcedTrueDamageAsync(
                    choiceContext,
                    cardPlay.Target,
                    totalDamage,
                    card.Owner?.Creature,
                    card);
            }
            else if (unblockable)
            {
                // 无视格挡伤害（保留常规增伤与命中钩子）。
                await CreatureCmd.Damage(
                    choiceContext,
                    cardPlay.Target,
                    totalDamage,
                    ValueProp.Move | ValueProp.Unblockable,
                    card,
                    cardPlay);
            }
            else
            {
                var attack = DamageCmd.Attack(damage)
                    .FromCard(card, cardPlay)
                    .WithHitCount(Math.Max(1, hitCount))
                    .WithNoAttackerAnim()
                    .Targeting(cardPlay.Target);

                if (!HornetCreatureVisuals.HasVfxFrames(AttackVfxName))
                {
                    // 自定义刀光特效缺失时回退原版斩击命中特效。
                    attack = attack.WithHitFx("vfx/vfx_attack_slash");
                }

                await attack.Execute(choiceContext);
            }
        }
        finally
        {
            if (visuals != null && GodotObject.IsInstanceValid(visuals))
            {
                bool combatStillRunning = CombatManager.Instance.IsInProgress && !CombatManager.Instance.IsOverOrEnding;
                if (combatStillRunning)
                {
                    visuals.RestoreVisualPosition(RestoreDuration);
                    await Cmd.CustomScaledWait(0.05f, 0.08f);
                }
                else
                {
                    visuals.ResetVisualPositionImmediate();
                }
            }
        }
    }
}
