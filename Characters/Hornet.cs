using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Entities.Characters;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Pools;
using STS2RitsuLib.Scaffolding.Characters;

namespace SilksongMod.Characters;

/// <summary>
/// 最小可运行角色：大黄蜂（Hornet）。
/// 视觉、界面与音效资源暂通过 PlaceholderCharacterId 复用原版铁甲战士，后续可逐步替换为专属资源。
/// </summary>
public sealed class Hornet : ModCharacterTemplate<HornetCardPool, HornetRelicPool, HornetPotionPool>
{
    /// <summary>
    /// 占位阶段复用铁甲战士的专属资源，避免缺失贴图/场景/音效导致报错。
    /// </summary>
    public override string PlaceholderCharacterId => "ironclad";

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
    /// 选人界面背景大立绘：RitsuLib 0.6.24 支持直接传 Texture2D，会自动铺满选人背景容器。
    /// </summary>
    public override string? CustomCharacterSelectBgPath =>
        ExistsOrPlaceholder(SilksongAssetPaths.CharacterSelectBackground(), base.CustomCharacterSelectBgPath);

    /// <summary>选人界面底部缩略图（已解锁）。</summary>
    public override string? CustomCharacterSelectIconPath =>
        ExistsOrPlaceholder(SilksongAssetPaths.CharacterSelectIcon(), base.CustomCharacterSelectIconPath);

    /// <summary>选人界面底部缩略图（未解锁）；未放入图片时回退铁甲战士占位。</summary>
    public override string? CustomCharacterSelectLockedIconPath =>
        ExistsOrPlaceholder(SilksongAssetPaths.CharacterSelectLockedIcon(), base.CustomCharacterSelectLockedIconPath);

    /// <summary>顶部状态栏/通用角色小头像贴图。</summary>
    public override string? CustomIconTexturePath =>
        ExistsOrPlaceholder(SilksongAssetPaths.CharacterIcon(), base.CustomIconTexturePath);

    /// <summary>顶部状态栏/通用角色小头像描边贴图；未放入图片时回退铁甲战士占位。</summary>
    public override string? CustomIconOutlineTexturePath =>
        ExistsOrPlaceholder(SilksongAssetPaths.CharacterIconOutline(), base.CustomIconOutlineTexturePath);

    /// <summary>顶部状态栏实际使用的角色图标控件（PNG 会被 RitsuLib 自动包装为 TextureRect）。</summary>
    public override string? CustomIconPath =>
        ExistsOrPlaceholder(SilksongAssetPaths.CharacterIcon(), base.CustomIconPath);

    /// <summary>地图上的角色标记；未放入图片时回退铁甲战士占位。</summary>
    public override string? CustomMapMarkerPath =>
        ExistsOrPlaceholder(SilksongAssetPaths.MapMarker(), base.CustomMapMarkerPath);

    /// <summary>
    /// 模组自有图片已导入且存在时使用新路径，否则沿用 placeholder（铁甲战士）的原版路径，避免缺图报错。
    /// </summary>
    private static string? ExistsOrPlaceholder(string modPath, string? placeholderPath)
    {
        return ResourceLoader.Exists(modPath) ? modPath : placeholderPath;
    }

    /// <summary>
    /// 初始牌组：独立的大黄蜂基础牌（5 丝针击 + 4 丝线格挡 + 1 穿丝重击）。
    /// </summary>
    protected override IEnumerable<CardModel> LocalStartingDeck
    {
        get
        {
            yield return ModelDb.Card<HornetStrike>();
            yield return ModelDb.Card<HornetStrike>();
            yield return ModelDb.Card<HornetStrike>();
            yield return ModelDb.Card<HornetStrike>();
            yield return ModelDb.Card<HornetStrike>();
            yield return ModelDb.Card<HornetDefend>();
            yield return ModelDb.Card<HornetDefend>();
            yield return ModelDb.Card<HornetDefend>();
            yield return ModelDb.Card<HornetDefend>();
            yield return ModelDb.Card<HornetBash>();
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
