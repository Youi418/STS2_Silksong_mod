using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Unlocks;
using SilksongMod.Assets;
using SilksongMod.Cards;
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

    private Material? _cachedFrameMaterial;
    private bool _frameMaterialChecked;

    public Material? PoolFrameMaterial
    {
        get
        {
            if (_cachedFrameMaterial != null && GodotObject.IsInstanceValid(_cachedFrameMaterial))
            {
                return _cachedFrameMaterial;
            }

            if (_frameMaterialChecked && _cachedFrameMaterial == null)
            {
                return null;
            }

            _frameMaterialChecked = true;
            _cachedFrameMaterial = ResourceLoader.Exists(SilksongAssetPaths.HornetCardFrameMaterial)
                ? ResourceLoader.Load<Material>(SilksongAssetPaths.HornetCardFrameMaterial, null, ResourceLoader.CacheMode.Reuse)
                : null;
            return _cachedFrameMaterial;
        }
    }

    protected override CardModel[] GenerateAllCards()
    {
        return Array.Empty<CardModel>();
    }

    /// <summary>
    /// 池过滤：
    /// 1. 蓄力斩池代表过滤：反编译核实 <c>CardPoolModel.GetUnlockedCards</c> 统一经由此虚方法过滤，
    ///    而 <c>CardCreationOptions.GetPossibleCards</c>（战后/事件/修饰符奖励）、
    ///    <c>MerchantInventory.GetDefaultCharacterCardEntries</c>（商店角色牌槽）、
    ///    <c>CardFactory.GetDefaultTransformationOptions</c>（变形候选池）以及
    ///    AttackPotion / Discovery / White Noise 等战斗生成入口全部经 <c>GetUnlockedCards</c> 取池。
    ///    这里仅保留 <see cref="HornetCrestChargeSlashCard.IsPoolRepresentative"/> 为 true 的
    ///    <see cref="HornetHunterChargeSlash"/>（1 张罕见蓄力斩，池权重严格 1×），
    ///    其余 7 张女巫/建筑师/萨满/远航者/收割者/漫游者/野兽蓄力斩不进入任何随机候选池，
    ///    仅由切纹章替换 / 奖励与商店展示对齐钩子按当前激活纹章生成。
    /// 2. 仅衍生牌过滤：<see cref="HornetTwinClawMirror"/>【双生爪镜】仅由【爪镜】生成，
    ///    严禁进入奖励池、商店、变形池与战斗随机生成池。
    /// </summary>
    protected override IEnumerable<CardModel> FilterThroughEpochs(UnlockState unlockState, IEnumerable<CardModel> cards)
    {
        return cards
            .Where(card => (card is not HornetCrestChargeSlashCard chargeSlash || chargeSlash.IsPoolRepresentative)
                           && card is not HornetTwinClawMirror)
            .ToList();
    }
}
