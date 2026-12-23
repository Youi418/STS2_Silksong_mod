using System;
using MegaCrit.Sts2.Core.Entities.Relics;
using SilksongMod.Assets;
using SilksongMod.Cards;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 收割者纹章（织巢礼拜堂三选一获取，<see cref="RelicRarity.Event"/>，不进常规遗物池）：
/// - 槽位：白 1（开 1/锁 0）｜红 2（开 1/锁 1）｜蓝 2（开 1/锁 1）｜黄 2（开 1/锁 1）；
/// - 专属牌：`[收割者]攻击` / `[收割者]缚丝` / `[收割者]蓄力斩`（切纹章时自动整套替换并继承升级与附魔）；
/// - 缚丝效果由 <see cref="Powers.HornetReaperBindPower"/> 承载：本回合织针攻击额外 +1 丝，每次命中往手牌生成【灵丝球】。
/// </summary>
public sealed class HornetReaperCrest : HornetCrestRelic
{
    private const string AssetFileStem = "silksong_mod_relic_hornet_reaper_crest";

    public override RelicRarity Rarity => RelicRarity.Event;

    public override int WhiteSlotTotal => 1;

    public override int RedSlotTotal => 2;

    public override int BlueSlotTotal => 2;

    public override int YellowSlotTotal => 2;

    public override int DefaultUnlockedWhite => 1;

    public override int DefaultUnlockedRed => 1;

    public override int DefaultUnlockedBlue => 1;

    public override int DefaultUnlockedYellow => 1;

    public override Type AttackCardType => typeof(HornetReaperAttack);

    public override Type BindCardType => typeof(HornetReaperBind);

    public override Type? ChargeAttackCardType => typeof(HornetReaperChargeSlash);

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
