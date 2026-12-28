using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂（女巫纹章）专属负面状态【扭曲根须】（<see cref="PowerType.Debuff"/>、<see cref="PowerStackType.Counter"/>）：
/// - 永不衰减，层数即回合结束伤害；
/// - 在玩家回合结束时（<see cref="BeforeSideTurnEnd"/>，<c>side == CombatSide.Player</c>）
///   对持有者造成等于层数的伤害（<see cref="ValueProp.Unpowered"/>），不减少/不移除层数；
/// - 目标死亡时（<see cref="AfterDeath"/>，反编译核实签名：
///   <c>AfterDeath(PlayerChoiceContext, Creature, CardModel?, bool, float)</c>）：
///   若 <c>creature == Owner</c> 且非「移除被阻止」，优先向 <c>Applier?.Player</c> 返还 2 点灵丝，
///   否则回退到战斗队伍中的大黄蜂玩家，调用 <see cref="SilkResource.GainSilk"/>。
/// </summary>
public sealed class HornetTwistedRootsPower : ModPowerTemplate
{
    /// <summary>层数永不衰减。</summary>
    public const bool DecaysEachTurn = false;

    /// <summary>目标死亡时返还的灵丝数量。</summary>
    public const int SilkRefundOnDeath = 2;

    public override PowerType Type => PowerType.Debuff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetTwistedRootsPowerIcon(),
            SilksongAssetPaths.VanillaHornetTwistedRootsPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetTwistedRootsPowerIcon(),
            SilksongAssetPaths.VanillaHornetTwistedRootsPowerIconPlaceholder));

    public override LocString Description =>
        !base.IsMutable || base.Owner == null
            ? new LocString("powers", base.Id.Entry + ".preview")
            : base.Description;

    /// <summary>
    /// 玩家回合结束时，对持有者造成等于当前层数的伤害（不受力量等增伤影响，不移除也不减少层数）。
    /// </summary>
    public override async Task BeforeSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player)
        {
            return;
        }

        Creature? owner = base.Owner;
        if (owner == null || owner.IsDead)
        {
            return;
        }

        int layers = Amount;
        if (layers <= 0)
        {
            return;
        }

        await CreatureCmd.Damage(
            choiceContext,
            owner,
            layers,
            ValueProp.Unpowered,
            base.Applier,
            null,
            null);
    }

    /// <summary>
    /// 目标死亡：若击杀者是持有者本人（或回退到队伍中的大黄蜂玩家），返还 2 点灵丝。
    /// 反编译核实：<c>Hook.AfterDeath</c> 在移除死亡生物的 Power 之前分发，
    /// 因此此处仍可读取 <c>Owner</c> / <c>Applier</c>。
    /// </summary>
    public override async Task AfterDeath(
        PlayerChoiceContext choiceContext,
        Creature creature,
        CardModel? source,
        bool wasRemovalPrevented,
        float deathAnimLength)
    {
        if (wasRemovalPrevented || creature == null || base.Owner == null || !ReferenceEquals(creature, base.Owner))
        {
            return;
        }

        Player? hornetPlayer = base.Applier?.Player;
        if (hornetPlayer == null)
        {
            IReadOnlyList<Player>? players = creature.CombatState?.Players;
            if (players != null)
            {
                foreach (Player candidate in players)
                {
                    if (candidate != null && HornetCrestRules.IsHornetPlayer(candidate))
                    {
                        hornetPlayer = candidate;
                        break;
                    }
                }
            }
        }

        if (hornetPlayer == null)
        {
            return;
        }

        await SilkResource.GainSilk(hornetPlayer, SilkRefundOnDeath, null);
    }
}
