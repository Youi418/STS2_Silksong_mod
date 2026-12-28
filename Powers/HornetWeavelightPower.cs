using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using SilksongMod.Relics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂蓝色工具【织光仪】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - <see cref="PowerModel.Amount"/> = 每回合开始【丝之心】保底补丝目标值的增量（每张织光仪 +1，多张叠加累加）；
/// - 回合开始统一结算目标值：<c>target = HornetSilkHeartRelic.GetCollectedCount(owner) + weavelightAmount</c>；
/// - 持有【丝之心】时由 <see cref="HornetSilkHeartRelic.BeforeSideTurnStart"/> 统一按上述目标值补足一次；
///   无【丝之心】时由本 Power 负责补足至等于层数，避免双处重复补丝；
/// - 原「每回合额外 +2(3) 丝 / 每消耗 3 丝得格挡」已移除。
/// </summary>
public sealed class HornetWeavelightPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetWeavelightPowerIcon(),
            SilksongAssetPaths.VanillaHornetWeavelightPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetWeavelightPowerIcon(),
            SilksongAssetPaths.VanillaHornetWeavelightPowerIconPlaceholder));

    public override LocString Description =>
        !base.IsMutable || base.Owner == null
            ? new LocString("powers", base.Id.Entry + ".preview")
            : base.Description;

    /// <summary>读取指定玩家当前【织光仪】提供的保底补丝目标增量（未持有返回 0）。</summary>
    public static int GetBonusTargetFor(Player? player)
    {
        Creature? owner = player?.Creature;
        if (owner == null || owner.IsDead)
        {
            return 0;
        }

        HornetWeavelightPower? power = owner.GetPower<HornetWeavelightPower>();
        return power != null && power.Amount > 0 ? power.Amount : 0;
    }

    /// <summary>无【丝之心】时负责回合开始补足至等于织光仪层数；持有丝之心时交由丝之心统一结算。</summary>
    public override async Task BeforeSideTurnStart(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side != CombatSide.Player
            || base.Owner == null
            || base.Owner.IsDead
            || participants == null
            || !ContainsCreature(participants, base.Owner)
            || Amount <= 0)
        {
            return;
        }

        Player? player = base.Owner.Player;
        if (player == null)
        {
            return;
        }

        if (HornetSilkHeartRelic.GetCollectedCount(player) > 0)
        {
            return;
        }

        int target = Amount;
        int current = SilkResource.GetSilk(player);
        if (current >= target)
        {
            return;
        }

        await SilkResource.GainSilk(player, target - current, this);
    }

    private static bool ContainsCreature(IReadOnlyList<Creature> participants, Creature target)
    {
        for (int i = 0; i < participants.Count; i++)
        {
            if (ReferenceEquals(participants[i], target))
            {
                return true;
            }
        }

        return false;
    }
}
