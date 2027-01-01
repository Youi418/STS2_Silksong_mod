using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using SilksongMod.Powers;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 大黄蜂专属 Boss 遗物【生质液腺】（当前版本无 <c>RelicRarity.Boss</c>，原版 Boss 遗物如 SneckoEye / CallingBell /
/// RunicPyramid 等均使用 <see cref="RelicRarity.Ancient"/>，故按同层级 Boss/先古遗物稀有度注册进 HornetRelicPool）：
/// 1. 每场战斗开始时获得 6 点【生质护甲】：在首回合 <see cref="BeforeSideTurnStart"/>
///    （晚于 <see cref="HornetCharacterCombatDriver.BeforeCombatStart"/> 的 <see cref="HornetPlasmiumRules.ClearForPlayer"/>）发放，
///    且以每场战斗一次性守卫与 <c>combatState.RoundNumber == 1</c> 防止重复/额外回合重复发放；
/// 2. 处于【生质过载】（<see cref="HornetPlasmiumOverloadPower"/>）状态下，每回合额外获得 1 点能量：
///    在玩家每回合能量重置后 <see cref="AfterEnergyReset"/> 中检查并 <c>Flash()</c>、<c>PlayerCmd.GainEnergy(1m)</c>。
/// </summary>
public sealed class HornetPlasmiumGlandRelic : ModRelicTemplate
{
    private const string AssetFileStem = "silksong_mod_relic_hornet_plasmium_gland";
    private const decimal StartArmor = 6m;
    private const decimal OverloadEnergyBonus = 1m;

    private bool _grantedThisCombat;

    public override RelicRarity Rarity => RelicRarity.Ancient;

    public override RelicAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.RelicTexture(AssetFileStem),
            SilksongAssetPaths.VanillaRelicIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.RelicOutlineTexture(AssetFileStem),
            SilksongAssetPaths.VanillaRelicIconOutlinePlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.RelicTexture(AssetFileStem),
            SilksongAssetPaths.VanillaRelicBigIconPlaceholder));

    public override Task BeforeCombatStart()
    {
        _grantedThisCombat = false;
        return Task.CompletedTask;
    }

    public override async Task BeforeSideTurnStart(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side != CombatSide.Player || _grantedThisCombat || combatState == null || combatState.RoundNumber != 1)
        {
            return;
        }

        Creature? owner = base.IsMutable ? base.Owner?.Creature : null;
        if (owner == null || owner.IsDead || !ContainsParticipant(participants, owner))
        {
            return;
        }

        _grantedThisCombat = true;
        Flash();
        await HornetPlasmiumRules.GainArmorAsync(choiceContext, owner, StartArmor, owner, null);
    }

    public override async Task AfterEnergyReset(Player player)
    {
        Player? owner = base.IsMutable ? base.Owner : null;
        if (owner == null
            || player == null
            || !ReferenceEquals(player, owner)
            || !CombatManager.Instance.IsInProgress)
        {
            return;
        }

        Creature? creature = owner.Creature;
        if (creature == null
            || creature.IsDead
            || creature.GetPower<HornetPlasmiumOverloadPower>() is not { Amount: > 0 })
        {
            return;
        }

        Flash();
        await PlayerCmd.GainEnergy(OverloadEnergyBonus, owner);
    }

    public override Task AfterCombatEnd(CombatRoom room)
    {
        _grantedThisCombat = false;
        return Task.CompletedTask;
    }

    private static bool ContainsParticipant(IReadOnlyList<Creature>? participants, Creature ownerCreature)
    {
        if (participants == null)
        {
            return false;
        }

        for (int i = 0; i < participants.Count; i++)
        {
            if (ReferenceEquals(participants[i], ownerCreature))
            {
                return true;
            }
        }

        return false;
    }
}
