using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂蓝色工具【针徽】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Single"/>）：
/// - 本场战斗中，每当你打出任意【蓄力斩】（<see cref="HornetCrestChargeSlashCard"/>）后，
///   在其尚位于 Play 堆时自动将其返回手牌；
/// - 若回手时手牌已满（10 张），将手牌中最后获得的非【佩戴】/非当前牌送回抽牌堆顶，再将【蓄力斩】置入手牌
///   （复用 <see cref="HornetWornRules.EnsureHandRoomForWornAsync"/>，与【佩戴】回手机制一致）；
/// - 已移除旧的蓄力斩费用 -1 逻辑。
/// </summary>
public sealed class HornetPinBadgePower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Single;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetPinBadgePowerIcon(),
            SilksongAssetPaths.VanillaHornetPinBadgePowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetPinBadgePowerIcon(),
            SilksongAssetPaths.VanillaHornetPinBadgePowerIconPlaceholder));

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Player? player = base.Owner?.Player;
        if (base.Owner == null
            || base.Owner.IsDead
            || player == null
            || Amount <= 0
            || cardPlay == null
            || cardPlay.Player != player
            || cardPlay.Card is not HornetCrestChargeSlashCard slash
            || !slash.IsMutable
            || !ReferenceEquals(slash.Owner, player)
            || CombatManager.Instance.IsOverOrEnding)
        {
            return;
        }

        if (slash.Pile?.Type != PileType.Play)
        {
            return;
        }

        // 【虚空浪潮】强制消耗优先于针徽自动回手：不把濒临消耗的蓄力斩拉回手牌。
        if (HornetVoidTidePower.ShouldForceExhaust(base.Owner, slash))
        {
            return;
        }

        if (!await HornetWornRules.EnsureHandRoomForWornAsync(player))
        {
            return;
        }

        if (slash.Pile?.Type != PileType.Play || CombatManager.Instance.IsOverOrEnding)
        {
            return;
        }

        await CardPileCmd.Add(slash, PileType.Hand, CardPilePosition.Bottom);
    }
}
