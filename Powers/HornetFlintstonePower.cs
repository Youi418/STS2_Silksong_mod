using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using SilksongMod.Vfx;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂【燧石烈焰】（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Single"/>）：
/// - 本回合有效，我方回合结束时（<see cref="AfterSideTurnEnd"/>，<c>side == CombatSide.Player</c>）自动移除；
/// - <see cref="ModifyDamageMultiplicative"/>：当来源为持有者的【织针】攻击（<see cref="SilkKeywords.IsHornetNeedle"/>）
///   或任意纹章【蓄力斩】（<see cref="HornetCrestChargeSlashCard"/>）时返回 <c>1.5m</c>，
///   与猎手专注、野兽缚丝等其它乘区正常连乘。
/// </summary>
public sealed class HornetFlintstonePower : ModPowerTemplate
{
    private const decimal DamageMultiplier = 1.5m;

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Single;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetFlintstonePowerIcon(),
            SilksongAssetPaths.VanillaHornetFlintstonePowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetFlintstonePowerIcon(),
            SilksongAssetPaths.VanillaHornetFlintstonePowerIconPlaceholder));

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        MegaCrit.Sts2.Core.ValueProps.ValueProp props,
        Creature? dealer,
        MegaCrit.Sts2.Core.Models.CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (base.Owner == null || cardSource == null)
        {
            return 1m;
        }

        Player? player = base.Owner.Player;
        if (player == null || cardSource.Owner != player)
        {
            return 1m;
        }

        bool isNeedleAttack = cardSource.Type == CardType.Attack && SilkKeywords.IsHornetNeedle(cardSource);
        bool isChargeSlash = cardSource is HornetCrestChargeSlashCard;
        return isNeedleAttack || isChargeSlash ? DamageMultiplier : 1m;
    }

    /// <summary>施加时开启火刀持续环绕火星光环。</summary>
    public override Task AfterApplied(Creature? applier, MegaCrit.Sts2.Core.Models.CardModel? cardSource)
    {
        Creature? owner = base.Owner;
        if (owner != null)
        {
            HornetCombatVfx.StartFlintSparkHalo(owner);
        }

        return Task.CompletedTask;
    }

    /// <summary>移除时立即关闭并销毁火刀火星光环。</summary>
    public override Task AfterRemoved(Creature oldOwner)
    {
        HornetCombatVfx.StopFlintSparkHalo(oldOwner);
        return Task.CompletedTask;
    }

    /// <summary>我方回合结束时自动移除（并立即关闭火刀火星光环）。</summary>
    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side == CombatSide.Player)
        {
            HornetCombatVfx.StopFlintSparkHalo(base.Owner);
            await PowerCmd.Remove(this);
        }
    }
}
