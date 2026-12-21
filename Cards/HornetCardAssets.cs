using SilksongMod.Assets;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 大黄蜂卡牌贴图兜底辅助：卡图优先使用模组目录
/// res://silksong_mod/images/packed/card_portraits/hornet/&lt;card_entry&gt;.png，
/// 尚未放置时回退到原版 BETA 占位卡图，避免卡面空白。
/// </summary>
internal static class HornetCardAssets
{
    public static CardAssetProfile ProfileFor(string cardEntryLower)
    {
        return new CardAssetProfile(
            PortraitPath: SilksongAssetPaths.ExistsOrPlaceholder(
                SilksongAssetPaths.CardPortrait(cardEntryLower),
                SilksongAssetPaths.VanillaCardPortraitPlaceholder));
    }
}
