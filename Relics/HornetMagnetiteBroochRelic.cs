using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Rooms;
using SilksongMod.Assets;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 大黄蜂专属遗物【磁石胸针】（<see cref="RelicRarity.Rare"/>，进入 HornetRelicPool 稀有池）：
/// 重写 <see cref="AfterRoomEntered"/>：每次进入事件房（<see cref="EventRoom"/>）时，<c>Flash()</c> 并获得 50 金币。
/// </summary>
public sealed class HornetMagnetiteBroochRelic : ModRelicTemplate
{
    private const string AssetFileStem = "silksong_mod_relic_hornet_magnetite_brooch";
    private const decimal EventRoomGold = 50m;

    public override RelicRarity Rarity => RelicRarity.Rare;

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

    public override async Task AfterRoomEntered(AbstractRoom room)
    {
        Player? owner = base.IsMutable ? base.Owner : null;
        if (owner == null || room is not EventRoom)
        {
            return;
        }

        Flash();
        await PlayerCmd.GainGold(EventRoomGold, owner);
    }
}
