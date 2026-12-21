using MegaCrit.Sts2.Core.Entities.Relics;
using SilksongMod.Assets;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 初始纹章遗物「猎手纹章」骨架。
/// 本轮仅完成注册、文案与占位图标；攻击范围、专注层数与伤害倍率等机制尚未实现，不在代码中硬编码。
/// </summary>
public sealed class HunterCrest : ModRelicTemplate
{
    /// <summary>
    /// 对应 ModelId：SILKSONG_MOD_RELIC_HUNTER_CREST；资源文件名使用其全小写形式。
    /// </summary>
    private const string AssetFileStem = "silksong_mod_relic_hunter_crest";

    public override RelicRarity Rarity => RelicRarity.Starter;

    /// <summary>
    /// 目标贴图路径：
    /// 主图/大图 res://silksong_mod/images/relics/silksong_mod_relic_hunter_crest.png（256×256）
    /// 轮廓图   res://silksong_mod/images/relics/silksong_mod_relic_hunter_crest_outline.png（256×256）
    /// 未放置真图时通过 ExistsOrPlaceholder 自动回退原版占位资源，避免加载报错。
    /// </summary>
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
}
