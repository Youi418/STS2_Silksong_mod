using System;
using MegaCrit.Sts2.Core.Entities.Relics;
using SilksongMod.Assets;
using SilksongMod.Cards;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Relics;

/// <summary>
/// 漫游者纹章（织巢礼拜堂三选一获取，<see cref="RelicRarity.Event"/>，不进常规遗物池）：
/// - 槽位：白 1（开 1/锁 0）｜红 1（开 1/锁 0）｜蓝 2（开 0/锁 2）｜黄 3（开 2/锁 1）；
/// - 专属牌：`[漫游者]攻击`（3(5)×2）/ `[漫游者]缚丝` / `[漫游者]蓄力斩`（4(5)×5）；
/// - 缚丝效果由 <see cref="Powers.HornetWandererBindPower"/> 承载：本回合内每第 3 张织针攻击牌伤害翻倍。
/// </summary>
public sealed class HornetWandererCrest : HornetCrestRelic
{
    private const string AssetFileStem = "silksong_mod_relic_hornet_wanderer_crest";

    public override RelicRarity Rarity => RelicRarity.Event;

    public override int WhiteSlotTotal => 1;

    public override int RedSlotTotal => 1;

    public override int BlueSlotTotal => 2;

    public override int YellowSlotTotal => 3;

    public override int DefaultUnlockedWhite => 1;

    public override int DefaultUnlockedRed => 1;

    public override int DefaultUnlockedBlue => 0;

    public override int DefaultUnlockedYellow => 2;

    public override Type AttackCardType => typeof(HornetWandererAttack);

    public override Type BindCardType => typeof(HornetWandererBind);

    public override Type? ChargeAttackCardType => typeof(HornetWandererChargeSlash);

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
