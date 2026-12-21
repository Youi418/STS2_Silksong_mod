using System;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Saves.Runs;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 初始纹章遗物「猎手纹章」：
/// - 继承通用纹章底座 <see cref="LittleHornetCrestRelic"/>（不可丢失、四色插槽数据模型、存档持久化、装牌联动【佩戴】）；
/// - 开局默认解锁 1 白、1 红、1 蓝、1 黄（共 4 槽），其余槽位锁定；
/// - 总槽位配置暂定 白 2 / 红 2 / 蓝 1 / 黄 2（共 7 槽，不超过单纹章 7 槽上限），后续按猎手纹章独立文档微调；
/// - 累计专注命中次数（0～12）通过 [SavedProperty] 持久化，跨战斗与读档均不清零；
/// - 攻击范围（2～5 号位）、专注增伤（6 层 ×1.3 / 12 层 ×1.5）、10% 拼刀与下劈锁位移由 HunterFocusRules 统一实现。
/// </summary>
public sealed class HunterCrest : LittleHornetCrestRelic
{
    /// <summary>
    /// 对应 ModelId：SILKSONG_MOD_RELIC_HUNTER_CREST；资源文件名使用其全小写形式。
    /// </summary>
    private const string AssetFileStem = "silksong_mod_relic_hunter_crest";

    public override RelicRarity Rarity => RelicRarity.Starter;

    // 猎手纹章总槽位配置（暂定：2 白 + 2 红 + 1 蓝 + 2 黄 = 7，≤ 单纹章上限 7）。
    public override int WhiteSlotTotal => 2;

    public override int RedSlotTotal => 2;

    public override int BlueSlotTotal => 1;

    public override int YellowSlotTotal => 2;

    // 猎手纹章专属 5 张牌（普通攻击 / 冲刺攻击 / 下劈 / 缚丝 / 蓄力攻击）。
    public override Type AttackCardType => typeof(HunterAttack);

    public override Type DashAttackType => typeof(HunterDashAttack);

    public override Type DiveCardType => typeof(HunterDive);

    public override Type BindCardType => typeof(HunterBind);

    public override Type ChargeAttackType => typeof(HunterChargeAttack);

    /// <summary>猎手纹章射程：仅在 2～5 号位可命中，1/6 号位空挥。</summary>
    public override bool IsNeedleAttackInRange(Player? player)
    {
        return LittleHornetSpatialRules.IsInHunterRange(player);
    }

    // 初始默认解锁：1 白、1 红、1 蓝、1 黄（其余锁定，由「忆境记忆盒」解锁）。

    private int _focusHits;

    /// <summary>
    /// [SavedProperty] 猎手跨战斗累计专注命中次数（0～12；跨战斗与读档均保留，单次受到 ≥10 点生命伤害清零）。
    /// </summary>
    [SavedProperty]
    public int FocusHits
    {
        get => _focusHits;
        set => _focusHits = Math.Clamp(value, 0, HunterFocusRules.MaxFocusHits);
    }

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
