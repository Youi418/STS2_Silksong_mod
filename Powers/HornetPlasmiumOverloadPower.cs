using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂【生质过载】（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Single"/>）：
/// - 当前持有的【生质护甲】达到 15 点（<see cref="HornetPlasmiumRules.OverloadThreshold"/>）时立即激活
///   （由 <see cref="HornetPlasmiumRules"/> 统一判定赋予）；
/// - 每回合开始（<see cref="BeforeSideTurnStart"/>，<c>side == CombatSide.Player</c> 且持有者参与本回合）自动获得 5 点【生质护甲】；
///   经由 <see cref="HornetPlasmiumRules.GainArmorAsync"/> 统一叠加，不会重复触发自身。
/// </summary>
public sealed class HornetPlasmiumOverloadPower : ModPowerTemplate
{
    public const int ArmorPerTurn = 5;

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Single;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetPlasmiumOverloadPowerIcon(),
            SilksongAssetPaths.VanillaHornetPlasmiumOverloadPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetPlasmiumOverloadPowerIcon(),
            SilksongAssetPaths.VanillaHornetPlasmiumOverloadPowerIconPlaceholder));

    /// <summary>玩家回合开始时自动获得 5 点【生质护甲】。</summary>
    public override async Task BeforeSideTurnStart(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side != CombatSide.Player)
        {
            return;
        }

        if (base.Owner is not Creature owner || owner.IsDead || participants == null)
        {
            return;
        }

        bool participates = false;
        for (int i = 0; i < participants.Count; i++)
        {
            if (ReferenceEquals(participants[i], owner))
            {
                participates = true;
                break;
            }
        }

        if (!participates)
        {
            return;
        }

        // 每回合过载自动回盾音效（原版 ui_lifeblood_regen.wav）。
        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolPlasmiumRegenSfx);

        await HornetPlasmiumRules.GainArmorAsync(
            choiceContext,
            owner,
            ArmorPerTurn,
            owner,
            null);
    }
}
