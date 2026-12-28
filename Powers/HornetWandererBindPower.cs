using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂【漫游者缚丝】状态（Buff / Counter），持续到我方回合结束：
/// - <see cref="PowerModel.Amount"/> = 当前每段伤害获得的格挡值（2 层；多重缚丝器触发两次叠加为 4 层）；
/// - 每段伤害（<see cref="AfterDamageGiven"/>）：仅当持有者打出的【织针】攻击或【蓄力斩】对敌方造成伤害时，
///   以 <see cref="ValueProp.Unpowered"/> 获得等于 <see cref="PowerModel.Amount"/> 的格挡（天然不受敏捷/脆弱影响）；
/// - 溅射等无 cardSource 的伤害被过滤，绝不重复叠盾；
/// - 我方回合结束时自动移除。
/// </summary>
public sealed class HornetWandererBindPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetWandererBindPowerIcon(),
            SilksongAssetPaths.VanillaHornetWandererBindPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetWandererBindPowerIcon(),
            SilksongAssetPaths.VanillaHornetWandererBindPowerIconPlaceholder));

    public override LocString Description =>
        !base.IsMutable || base.Owner == null
            ? new LocString("powers", base.Id.Entry + ".preview")
            : base.Description;

    /// <summary>【织针】攻击与全部【蓄力斩】的每段伤害均可触发格挡。</summary>
    private static bool IsWandererMultiHitCard(CardModel card)
    {
        return (card.Type == CardType.Attack && SilkKeywords.IsHornetNeedle(card))
               || card is HornetCrestChargeSlashCard;
    }

    /// <summary>每段伤害以 ValueProp.Unpowered 获得 Amount 点格挡（不受敏捷正负面影响与脆弱影响）。</summary>
    public override async Task AfterDamageGiven(
        PlayerChoiceContext choiceContext,
        Creature? dealer,
        DamageResult result,
        ValueProp props,
        Creature target,
        CardModel? cardSource)
    {
        if (base.Owner == null
            || base.Owner.IsDead
            || Amount <= 0
            || dealer != base.Owner
            || target == null
            || target.Side == base.Owner.Side
            || cardSource == null
            || base.Owner.Player == null
            || cardSource.Owner != base.Owner.Player
            || !IsWandererMultiHitCard(cardSource))
        {
            return;
        }

        await CreatureCmd.GainBlock(base.Owner, Amount, ValueProp.Unpowered, null);
    }

    /// <summary>我方回合结束时自动移除本 Power（层数不保留到下一回合）。</summary>
    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side == CombatSide.Player)
        {
            await PowerCmd.Remove(this);
        }
    }
}
