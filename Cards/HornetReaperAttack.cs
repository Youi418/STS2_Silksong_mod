using System;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Powers;

namespace SilksongMod.Cards;

/// <summary>
/// 收割者纹章专属 `[收割者]攻击`：1 费，攻击，带【织针】，单体目标，基础伤害 6(9)（产 1 丝）；
/// 回归 <see cref="HornetCrestAttackCard"/> 标准单体前冲收割大镰演出；
/// 对主目标造成伤害后，按自身 40% 基础溅射 +【长爪】层数（每层 +20%）合并为单次相邻溅射（<c>result.TotalDamage</c> 为基数）。
/// </summary>
public sealed class HornetReaperAttack : HornetCrestAttackCard
{
    private const decimal BaseSplashPercent = 40m;

    private static readonly Color ReaperVfxTint = new(1.25f, 1.25f, 1.25f, 1f);

    public HornetReaperAttack()
        : base("silksong_mod_card_hornet_reaper_attack")
    {
    }

    protected override string SlashAnimName => "crest_reaper_slash";

    protected override string? SlashVfxName => "crest_reaper_slash_vfx";

    protected override float SlashBodyFps => 18f;

    protected override float SlashVfxFps => 12f;

    protected override float SlashVfxScale => 1.45f;

    protected override Color? SlashVfxTint => ReaperVfxTint;

    protected override string SlashSfxPath => SilksongAssetPaths.CrestReaperSlashSfx;

    /// <summary>
    /// 主目标受击后合并结算相邻溅射：40%（自身）+【长爪】层数（每层 +20%），
    /// 基数取 <paramref name="result"/> 的最终总伤害（已含力量 / 易伤 / 收割者缚丝 +4 等全部加成）。
    /// </summary>
    public override async Task AfterDamageGiven(
        PlayerChoiceContext choiceContext,
        Creature? dealer,
        DamageResult result,
        ValueProp props,
        Creature target,
        CardModel? cardSource)
    {
        if (!base.IsMutable
            || !ReferenceEquals(cardSource, this)
            || base.Owner?.Creature == null
            || dealer == null
            || dealer != base.Owner.Creature
            || target == null
            || target.Side == dealer.Side
            || result == null
            || result.TotalDamage <= 0)
        {
            return;
        }

        decimal totalSplashPercent = BaseSplashPercent;
        HornetLongclawPower? longclaw = dealer.GetPower<HornetLongclawPower>();
        if (longclaw != null && longclaw.Amount > 0)
        {
            totalSplashPercent += longclaw.Amount;
        }

        await HornetLongclawPower.ApplyAdjacentSplashAsync(
            choiceContext,
            dealer,
            target,
            result.TotalDamage,
            totalSplashPercent);
    }
}
