using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;
using SilksongMod.Assets;
using STS2RitsuLib.Scaffolding.Content.Patches;

namespace SilksongMod.Pools;

/// <summary>
/// 大黄蜂专属卡池占位：暂未制作正式卡牌，先复用原版铁甲战士卡池内容，同时接入大黄蜂的能量图标与卡框材质。
/// </summary>
public sealed class HornetCardPool : CardPoolModel, IModTextEnergyIconPool, IModCardPoolFrameMaterial
{
    public override string Title => "hornet";

    public override string EnergyColorName => "hornet";

    /// <summary>
    /// 路径式的安全回退：若自定义卡框材质缺失，仍可回退到原版已存在的红色卡框材质。
    /// </summary>
    public override string CardFrameMaterialPath => "card_frame_red";

    public override Color DeckEntryCardColor => new Color("D62000");

    public override Color EnergyOutlineColor => new Color("802020");

    public override bool IsColorless => false;

    /// <summary>
    /// 卡牌描述富文本内嵌能量小图标（原版硬编码 res://images/packed/sprite_fonts/hornet_energy_icon.png，
    /// 由 RitsuLib 的 EnergyIconsFormatter 补丁替换为模组目录下的实际路径）。
    /// </summary>
    public string? TextEnergyIconPath =>
        ResourceLoader.Exists(SilksongAssetPaths.EnergySpriteFontIcon())
            ? SilksongAssetPaths.EnergySpriteFontIcon()
            : null;

    public Vector2I? TextEnergyIconSize => new Vector2I(24, 24);

    /// <summary>
    /// 自定义无染色卡框材质（保持 PS 原画颜色）；资源缺失时返回 null，回退到 CardFrameMaterialPath。
    /// </summary>
    public Material? PoolFrameMaterial =>
        ResourceLoader.Exists(SilksongAssetPaths.HornetCardFrameMaterial)
            ? ResourceLoader.Load<Material>(SilksongAssetPaths.HornetCardFrameMaterial)
            : null;

    protected override CardModel[] GenerateAllCards()
    {
        return ModelDb.CardPool<IroncladCardPool>().AllCards.ToArray();
    }
}
