using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂【风灵谣】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - 层数（<see cref="PowerModel.Amount"/>）= 每打 3 张牌回复的灵丝数，多张风灵谣叠加层数累加；
/// - 单场战斗累计出牌数，跨回合保留；每累计打出 3 张牌即重置计数并回复等同于层数的灵丝。
/// </summary>
public sealed class HornetSylphsongPower : ModPowerTemplate
{
    private const int CardsPerTrigger = 3;

    private int _cardsPlayedCount;

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetSylphsongPowerIcon(),
            SilksongAssetPaths.VanillaHornetSylphsongPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetSylphsongPowerIcon(),
            SilksongAssetPaths.VanillaHornetSylphsongPowerIconPlaceholder));

    public override LocString Description =>
        !base.IsMutable || base.Owner == null
            ? new LocString("powers", base.Id.Entry + ".preview")
            : base.Description;

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay == null
            || cardPlay.Player == null
            || cardPlay.Player.Creature != base.Owner)
        {
            return;
        }

        _cardsPlayedCount++;
        if (_cardsPlayedCount < CardsPerTrigger)
        {
            return;
        }

        _cardsPlayedCount = 0;
        Player? player = base.Owner.Player;
        if (player == null || Amount <= 0)
        {
            return;
        }

        await SilkResource.GainSilk(player, Amount, cardPlay.Card);
    }
}
