using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Characters;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using SilksongMod.Assets;
using SilksongMod.Pools;
using STS2RitsuLib.Scaffolding.Characters;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Characters;

/// <summary>
/// 最小可运行角色：大黄蜂（Hornet）。
/// 视觉、界面与音效资源暂通过 PlaceholderCharacterId 复用原版铁甲战士，后续可逐步替换为专属资源。
/// </summary>
public sealed class Hornet : ModCharacterTemplate<HornetCardPool, HornetRelicPool, HornetPotionPool>
{
    /// <summary>
    /// 大黄蜂持有卡牌时的专属外观覆盖：
    /// 基础卡框、丝线特效层（Overlay）、左上角费用图标与无染色卡框材质；
    /// 卡名横幅、肖像边框、卡图等字段保持 null，继续使用原版资源（保留稀有度区分与安全回退）。
    /// </summary>
    private static readonly CardAssetProfile HornetCardVisualProfile = CardAssetProfile.Empty with
    {
        FramePath = SilksongAssetPaths.HornetCardFrameTexture,
        EnergyIconPath = SilksongAssetPaths.EnergyIcon(),
        FrameMaterialPath = SilksongAssetPaths.HornetCardFrameMaterial,
        OverlayScenePath = SilksongAssetPaths.HornetSilkOverlayScene
    };

    /// <summary>
    /// 占位阶段复用铁甲战士的专属资源，避免缺失贴图/场景/音效导致报错。
    /// </summary>
    public override string PlaceholderCharacterId => "ironclad";

    /// <summary>
    /// 大黄蜂拥有原版占位卡牌时，统一套用上述卡牌视觉覆盖（不影响铁甲战士本人使用这些卡牌的显示）。
    /// </summary>
    public override CardAssetProfile? TryGetVanillaCardVisualOverrideForContext(CardModel card)
    {
        return HornetCardVisualProfile;
    }

    public override CharacterGender Gender => CharacterGender.Feminine;

    public override Color NameColor => new Color("C94C3B");

    public override int StartingHp => 80;

    public override int StartingGold => 99;

    public override float AttackAnimDelay => 0.15f;

    public override float CastAnimDelay => 0.25f;

    public override Color EnergyLabelOutlineColor => new Color("801212FF");

    public override Color DialogueColor => new Color("590700");

    public override VfxColor SpeechBubbleColor => VfxColor.Red;

    public override Color MapDrawingColor => new Color("CB282B");

    public override Color RemoteTargetingLineColor => new Color("E15847FF");

    public override Color RemoteTargetingLineOutline => new Color("801212FF");

    public override string CharacterSelectSfx => ModelDb.Character<Ironclad>().CharacterSelectSfx;

    public override string CharacterTransitionSfx => "event:/sfx/ui/wipe_ironclad";

    /// <summary>
    /// 占位初始牌组：复用原版铁甲战士的基础牌组（5 打击 + 4 防御 + 1 重击）。
    /// </summary>
    protected override IEnumerable<CardModel> LocalStartingDeck
    {
        get
        {
            yield return ModelDb.Card<StrikeIronclad>();
            yield return ModelDb.Card<StrikeIronclad>();
            yield return ModelDb.Card<StrikeIronclad>();
            yield return ModelDb.Card<StrikeIronclad>();
            yield return ModelDb.Card<StrikeIronclad>();
            yield return ModelDb.Card<DefendIronclad>();
            yield return ModelDb.Card<DefendIronclad>();
            yield return ModelDb.Card<DefendIronclad>();
            yield return ModelDb.Card<DefendIronclad>();
            yield return ModelDb.Card<Bash>();
        }
    }

    /// <summary>
    /// 占位初始遗物：复用原版铁甲战士初始遗物“燃烧之血”。
    /// </summary>
    protected override IReadOnlyList<RelicModel> LocalStartingRelics =>
    [
        ModelDb.Relic<BurningBlood>()
    ];

    public override List<string> GetArchitectAttackVfx()
    {
        return
        [
            "vfx/vfx_attack_blunt",
            "vfx/vfx_heavy_blunt",
            "vfx/vfx_attack_slash",
            "vfx/vfx_bloody_impact",
            "vfx/vfx_rock_shatter"
        ];
    }
}
