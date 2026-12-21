using System;
using Godot;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Assets;
using STS2RitsuLib.Scaffolding.Content.Patches;

namespace SilksongMod.Pools;

/// <summary>
/// 新「大黄蜂（Hornet）」专属卡池：包含白板起步牌、产/耗丝占位牌与防崩奖励占位牌，
/// 与小黄蜂（LittleHornetCardPool）及原版角色卡池严格隔离；共享同一套卡框/丝线/能量图标资源。
/// </summary>
public sealed class HornetCardPool : CardPoolModel, IModTextEnergyIconPool, IModCardPoolFrameMaterial
{
    public override string Title => "hornet";

    public override string EnergyColorName => "hornet";

    public override string CardFrameMaterialPath => "card_frame_red";

    public override Color DeckEntryCardColor => new Color("D62000");

    public override Color EnergyOutlineColor => new Color("802020");

    public override bool IsColorless => false;

    public string? TextEnergyIconPath => SilksongAssetPaths.EnergySpriteFontIcon();

    public Vector2I? TextEnergyIconSize => new Vector2I(24, 24);

    public Material? PoolFrameMaterial =>
        ResourceLoader.Exists(SilksongAssetPaths.HornetCardFrameMaterial)
            ? ResourceLoader.Load<Material>(SilksongAssetPaths.HornetCardFrameMaterial)
            : null;

    protected override CardModel[] GenerateAllCards()
    {
        return Array.Empty<CardModel>();
    }
}
