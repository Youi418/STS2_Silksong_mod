using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Relics;

using MegaCrit.Sts2.Core.HoverTips;
using SilksongMod.Mechanics;
namespace SilksongMod.Cards;

/// <summary>
/// 远航者纹章专属 `[远航者]攻击`：1 费，攻击，带【织针】，基础 5(8) 伤（产 1 丝）。
/// 按玩家独立追踪本场战斗累计打出次数（<c>WeaverSpindle</c> 战斗开始/结束清零）：
/// - 奇数次（第 1、3、5… 次）：6 帧鱼叉钩刺（24 FPS）+ 6 帧海蓝锯齿刺光（24 FPS）+ crest_seafarer_slash.ogg，
///   造成 5(8) 点普通伤害，并对目标施加 1 层【易伤】；
/// - 偶数次（第 2、4、6… 次）：同一本体动作 + 4 帧大幅海蓝撕裂波 crest_seafarer_tear_vfx（26 FPS）+
///   crest_seafarer_rend.ogg，伤害无视格挡（<see cref="ValueProp.Unblockable"/>）且额外造成 8(12) 点伤害（合计 13(20)）；
/// 卡面数值使用 <see cref="CalculatedDamageVar"/>，预览与实际结算均按当前奇偶次数动态计算。
/// </summary>
public sealed class HornetSeafarerAttack : HornetCrestAttackCard
{
    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            HoverTipFactory.FromPower<VulnerablePower>(),
            HoverTipFactory.Static(StaticHoverTip.Block));

    private const string CalculationBaseVar = "CalculationBase";
    private const string ExtraDamageVar = "ExtraDamage";
    private const string CalculatedDamageVarName = "CalculatedDamage";
    private const string EvenSlashVfxName = "crest_seafarer_tear_vfx";
    private const float EvenSlashVfxScale = 1.50f;
    private static readonly Color SeafarerVfxTint = new(1.25f, 1.25f, 1.25f, 1f);

    private static readonly Dictionary<ulong, int> AttackCountsByPlayer = new();

    public HornetSeafarerAttack()
        : base("silksong_mod_card_hornet_seafarer_attack")
    {
    }

    protected override string SlashAnimName => "crest_seafarer_slash";

    protected override string? SlashVfxName => "crest_seafarer_slash_vfx";

    protected override float SlashBodyFps => 22f;

    protected override float SlashVfxFps => 13f;

    protected override float SlashVfxScale => 1.35f;

    protected override Color? SlashVfxTint => SeafarerVfxTint;

    protected override string SlashSfxPath => SilksongAssetPaths.CrestSeafarerSlashSfx;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CalculationBaseVar(5m),
        new ExtraDamageVar(8m),
        new CalculatedDamageVar(ValueProp.Move).WithMultiplier(
            (CardModel card, Creature? _) => IsNextAttackEven(card.IsMutable ? card.Owner : null) ? 1m : 0m)
    ];

    /// <summary>清理指定玩家（或全部玩家）的本场战斗攻击计数，供战斗开始/结束时调用。</summary>
    public static void ResetCombatCounter(Player? player)
    {
        if (player == null)
        {
            AttackCountsByPlayer.Clear();
            return;
        }

        AttackCountsByPlayer.Remove(player.NetId);
    }

    public static void ClearAllCombatCounters()
    {
        AttackCountsByPlayer.Clear();
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null)
        {
            return;
        }

        int attackNumber = RegisterAttackPlayed(base.Owner);
        bool isEvenAttack = attackNumber % 2 == 0;
        int effectiveHitCount = Math.Max(1, 1 + HornetWandererCrest.GetBonusHitCount(base.Owner));
        decimal baseDamage = base.DynamicVars[CalculationBaseVar].BaseValue;
        decimal extraDamage = base.DynamicVars[ExtraDamageVar].BaseValue;

        if (isEvenAttack)
        {
            // 偶数次：破甲重斩，海蓝撕裂波 + crest_seafarer_rend.ogg，无视格挡并追加额外伤害。
            await ExecuteCrestSlashAsync(
                this,
                choiceContext,
                cardPlay,
                baseDamage,
                hitCount: effectiveHitCount,
                extraBonusDamage: extraDamage,
                unblockable: true,
                slashVfxOverride: EvenSlashVfxName,
                slashVfxScaleOverride: EvenSlashVfxScale,
                slashVfxTintOverride: SeafarerVfxTint,
                sfxPathOverride: SilksongAssetPaths.CrestSeafarerRendSfx);
        }
        else
        {
            // 奇数次：鱼叉钩刺 + 海蓝锯齿刺光。
            await ExecuteCrestSlashAsync(
                this,
                choiceContext,
                cardPlay,
                baseDamage,
                hitCount: effectiveHitCount);

            Creature? target = cardPlay.Target;
            if (base.Owner != null
                && target != null
                && !target.IsDead
                && target.CanReceivePowers)
            {
                await PowerCmd.Apply<VulnerablePower>(
                    choiceContext,
                    target,
                    1m,
                    base.Owner.Creature,
                    this);
            }
        }
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars[CalculationBaseVar].UpgradeValueBy(3m);
        base.DynamicVars[ExtraDamageVar].UpgradeValueBy(4m);
    }

    private static int GetAttackCount(Player? player)
    {
        return player != null && AttackCountsByPlayer.TryGetValue(player.NetId, out int count) ? count : 0;
    }

    private static bool IsNextAttackEven(Player? player)
    {
        return (GetAttackCount(player) + 1) % 2 == 0;
    }

    private static int RegisterAttackPlayed(Player player)
    {
        int next = GetAttackCount(player) + 1;
        AttackCountsByPlayer[player.NetId] = next;
        return next;
    }
}
